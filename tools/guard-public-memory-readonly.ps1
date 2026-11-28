# guard-public-memory-readonly.ps1
# 阶段 B 公共记忆治理只读扫描器（第一版）
# 设计依据：docs/60-执行/17-阶段B公共记忆只读扫描器设计.md v1.0
#
# 只读性硬约束：
#   - 只读取与报告，绝不创建/删除/移动/重命名/修改任何被扫描文件；
#   - 不修改 .gitignore / Git 配置 / Hook；不 add/commit/reset/checkout/clean；
#   - 不联网、不访问账户级记忆、不自动修复或清理；报告默认输出到控制台，
#     -Json 时输出 JSON 到标准输出；不默认在仓库创建报告文件。
#   - 为保证 git 只读命令不刷新 index，全程设置 GIT_OPTIONAL_LOCKS=0。
# 退出码：只读模式恒为 0（含发现 P0/P1/P2 及扫描不完整/失败）；报告字段照常表达风险与状态。
# 风险发现、扫描不完整、扫描错误仍分别通过 findings / p0-p1-p2 / scanStatus / scanErrors 字段表达，
# 不因退出码恒 0 而伪装为扫描成功；未来阻断模式须独立设计退出码与阻断策略，不得复用只读约定。

[CmdletBinding()]
param(
    [string]$Path = ".",
    [int]$MaxContentBytes = 1048576,      # 1MB，内容扫描性能阈值，可配置
    [int]$MaxDepth = 6,                   # 默认扫描深度，可配置
    [int]$MaxFileCount = 50000,           # 防止异常仓库扫描失控
    [int]$MaxExecutionTimeSec = 180,      # 防止长时间无响应
    [switch]$Json,                        # 输出 JSON 到 stdout
    [switch]$DeepScanHighRisk             # 高风险路径定向深入（可配置，默认关闭）
)

$ErrorActionPreference = 'Stop'
$RuleVersion = 'guard-public-memory-readonly/1.2-c1c3'

# 保存并恢复调用方环境变量与控制台编码，避免影响后续 Git/命令行操作
$script:gitOptionalLocksExisted = Test-Path Env:GIT_OPTIONAL_LOCKS
$script:gitOptionalLocksOldValue = if ($script:gitOptionalLocksExisted) { (Get-Item Env:GIT_OPTIONAL_LOCKS).Value } else { $null }
$script:oldConsoleOutputEncoding = [Console]::OutputEncoding
$script:oldOutputEncoding = $OutputEncoding
function Restore-GitOptionalLocks {
    if ($script:gitOptionalLocksExisted) {
        [System.Environment]::SetEnvironmentVariable('GIT_OPTIONAL_LOCKS',$script:gitOptionalLocksOldValue,'Process')
    } else {
        [System.Environment]::SetEnvironmentVariable('GIT_OPTIONAL_LOCKS',$null,'Process')
    }
}
function Restore-ConsoleEncoding {
    # 必须在所有 stdout 输出完成之后调用；提前恢复会把 ConvertTo-Json 的中文字段
    # 按调用方系统 ANSI 编码（如 gb2312）序列化，造成中文路径乱码。
    if ($null -ne $script:oldConsoleOutputEncoding) { [Console]::OutputEncoding = $script:oldConsoleOutputEncoding }
    if ($null -ne $script:oldOutputEncoding) { $OutputEncoding = $script:oldOutputEncoding }
}
function Test-GitOptionalLocksRestored {
    if ($script:gitOptionalLocksExisted) {
        return ((Test-Path Env:GIT_OPTIONAL_LOCKS) -and ((Get-Item Env:GIT_OPTIONAL_LOCKS).Value -ceq $script:gitOptionalLocksOldValue))
    }
    return -not (Test-Path Env:GIT_OPTIONAL_LOCKS)
}

# 只读：禁止 git 刷新 index / 写可选锁；正常结束与异常路径均在 finally 恢复
[System.Environment]::SetEnvironmentVariable('GIT_OPTIONAL_LOCKS','0','Process')
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$OutputEncoding = [Console]::OutputEncoding

try {

# ---------- 统计 ----------
$stats = [ordered]@{
    scanTime            = (Get-Date).ToString('o')
    repoPath            = $null
    branch              = $null
    ruleVersion         = $RuleVersion
    parameters          = [ordered]@{ maxContentBytes=$MaxContentBytes; maxDepth=$MaxDepth; maxFileCount=$MaxFileCount; maxExecutionTimeSec=$MaxExecutionTimeSec; deepScanHighRisk=[bool]$DeepScanHighRisk }
    totalFiles          = 0
    fullyScanned        = 0   # 完全扫描（内容+元数据）
    metadataScanned     = 0   # 元数据扫描
    notScanned          = 0   # 未扫描
    unparseable         = 0   # 无法解析
    overSizeLimit       = 0   # 超过大小限制
    overDepthDirs       = 0   # 超出扫描深度的目录
    excludedDirs        = 0   # 排除目录
    scanComplete        = $true
    scanStatus          = 'complete'
    scanStatusReason    = $null
    timeLimitReached    = $false
    fileCountLimitReached = $false
    enumerationFailures = 0
    scanErrors          = 0
    unscannedRanges     = 0
    copyDetectionDegraded = 0   # P1：副本检测能力降级次数（规范化/段落哈希异常）
    copyMethodFailures  = 0     # C3：三种方法中"实际失败"的方法次数（测试注入不计入）
    copyVerdicts        = [ordered]@{ confirmedCopy=0; noMatchComplete=0; indeterminate=0; notEvaluated=0 }  # C3：四态计数
    # C3-B 修正：基线完整性统计（E_req 必需基线缺失 / E_opt 枚举失败 / 基线方法计算失败）
    baselineRequiredMissing = 0     # E_req 必需基线 Test-Path=false 或从预期集合消失的数量
    baselineEnumFailure     = 0     # E_opt memory 枚举失败次数
    baselineMethodFailed    = 0     # 基线方法计算 failed 次数
    baselineDiscoveryComplete = $true # E_req 无缺失且 E_opt 枚举无失败；false 时禁止 no-match-complete
    gitOptionalLocksRestored = $false
    p0                  = 0
    p1                  = 0
    p2                  = 0
    info                = 0
}

$findings = [System.Collections.Generic.List[object]]::new()
$blindSpots = [System.Collections.Generic.List[object]]::new()
$overDepthList = [System.Collections.Generic.List[string]]::new()
$excludedList = [System.Collections.Generic.List[string]]::new()
$scanStateNoted = [System.Collections.Generic.List[object]]::new()
$scanErrors = [System.Collections.Generic.List[object]]::new()
$unscannedRanges = [System.Collections.Generic.List[object]]::new()
$limitState = @{ time=$false; fileCount=$false; fatal=$false }
# C3：实际副本检测降级标志——用于把降级传播到全局 scanStatus=partial。
# 仅"真实发生"的方法失败才置位；测试钩子注入的失败不置位（保持既有 H04 语义：注入不改变整体扫描状态）。
$script:actualCopyDegraded = $false
# C3：注入检测方法——集中识别现有测试钩子，避免在各哈希函数里散落判断；本轮不新增任何钩子。
function Test-CopyMethodInjected {
    param([string]$Which)  # 'norm' | 'para'
    return ($env:GUARD_TEST_INJECT_HASH_FAIL -in @('both', $Which))
}
# C3：登记一次"实际"降级并传播全局状态（测试注入不传播）。
function Register-ActualCopyDegradation {
    $script:actualCopyDegraded = $true
}

$sw = [System.Diagnostics.Stopwatch]::StartNew()
$repoRoot = (Resolve-Path -LiteralPath $Path).Path
# P2 修正：仓库根目录解析完成后立即赋值规范化绝对路径，避免 stats.repoPath 恒为 null。
# GetFullPath 对已绝对路径做规范化（消除 ./.. 与冗余分隔符），对含空格路径安全。
$stats.repoPath = [System.IO.Path]::GetFullPath($repoRoot)

function Add-ScanError {
    param([string]$Category,[string]$Target,[string]$Message,[string]$Impact)
    $err = [PSCustomObject][ordered]@{
        category=$Category; target=$Target; message=$Message; impact=$Impact
    }
    $scanErrors.Add($err)
    $stats.scanErrors++
    return $err
}

function Add-UnscannedRange {
    param([string]$Target,[string]$Reason,[string]$Kind)
    $range = [PSCustomObject][ordered]@{ target=$Target; reason=$Reason; kind=$Kind }
    $unscannedRanges.Add($range)
    $stats.unscannedRanges++
    return $range
}

function Set-ScanStatus {
    param([string]$Status,[string]$Reason,[string]$Target,[string]$Kind)
    if ($Status -eq 'failed') {
        $stats.scanStatus = 'failed'
        $stats.scanComplete = $false
        $limitState.fatal = $true
    } elseif ($stats.scanStatus -ne 'failed') {
        $stats.scanStatus = 'partial'
        $stats.scanComplete = $false
    }
    $stats.scanStatusReason = $Reason
    if ($Target) { Add-UnscannedRange $Target $Reason $Kind | Out-Null }
}

function Test-ScanBudget {
    param([string]$Context)
    if ($sw.Elapsed.TotalSeconds -gt $MaxExecutionTimeSec) {
        if (-not $limitState.time) {
            $limitState.time = $true
            $stats.timeLimitReached = $true
            Set-ScanStatus 'partial' "执行时间超过 ${MaxExecutionTimeSec}s，停止扫描：$Context" $Context 'time-limit'
        }
        return $false
    }
    if ($stats.totalFiles -ge $MaxFileCount) {
        if (-not $limitState.fileCount) {
            $limitState.fileCount = $true
            $stats.fileCountLimitReached = $true
            Set-ScanStatus 'partial' "达到 MaxFileCount=$MaxFileCount，停止扫描：$Context" $Context 'file-count-limit'
        }
        return $false
    }
    return $true
}

# ---------- 白名单 / 规则表（精确路径，非目录级豁免） ----------
# 第一类：明确公共治理文件（精确路径）
$firstClass = @(
    'AGENTS.md','README.md','BACKLOG.md','CHANGELOG.md',
    '.editorconfig','.gitattributes','.gitignore','LICENSE',
    'memory/MEMORY.md'
)
$firstClassLower = @{}
foreach ($fc in $firstClass) { $firstClassLower[$fc.ToLowerInvariant()] = $true }
# memory/YYYY-MM-DD.md 通过正则判定（精确格式）
$firstClassDateRegex = '^memory/\d{4}-\d{2}-\d{2}\.md$'

# 第二类：已核验正常项目文件（路径规则 + 依据）
$secondClassRules = @(
    @{ re='^unity-project/ProjectSettings/MemorySettings\.asset$'; use='Unity 内存设置'; basis='Unity 生成的项目设置资产' },
    @{ re='^unity-project/ProjectSettings/ProjectVersion\.txt$'; use='Unity 版本文件'; basis='Unity 生成的版本标记文本' },
    @{ re='^unity-project/Assets/.+/fragment_prop_memory\.png(\.meta)?$'; use='美术资产'; basis='图片资源，名称含 memory 但为美术道具' },
    @{ re='^\.github/ISSUE_TEMPLATE/[^/]+\.md$'; use='协作模板'; basis='已核验 issue 模板' },
    @{ re='^\.github/pull_request_template\.md$'; use='协作模板'; basis='已核验 PR 模板' },
    @{ re='^\.github/workflows-disabled/[^/]+\.ya?ml$'; use='未启用的CI配置'; basis='前序轮次已核验为未启用（workflows-disabled 目录不被 GitHub 执行）' },
    @{ re='^tools/[^/]+\.ps1$'; use='工具脚本'; basis='已核验的工具脚本' },
    @{ re='^tools/[^/]+runbook\.md$'; use='工具文档'; basis='已核验的 runbook' },
    @{ re='^tools/[^/]+\.json$'; use='工具模板'; basis='已核验的工具配置模板' },
    @{ re='^docs/60-执行/17-阶段B公共记忆只读扫描器设计\.md$'; use='阶段B正式设计文档'; basis='前序轮次已归档的正式设计依据，逐字路径核验' },
    # Unity 工程内已核验的正常项目数据/配置/文档（精确路径规则，非目录级豁免）
    @{ re='^unity-project/Assets/_Project/Data/CSV/[^/]+\.csv$'; use='游戏对话数据表'; basis='Unity 项目内已核验的对话/剧情 CSV 业务数据' },
    @{ re='^unity-project/Packages/(manifest|packages-lock)\.json$'; use='Unity 包管理配置'; basis='Unity Package Manager 生成/维护的依赖清单' },
    @{ re='^unity-project/ProjectSettings/[^/]+\.json$'; use='Unity 项目设置'; basis='Unity 生成的项目设置 JSON' },
    @{ re='^unity-project/\.gitignore$'; use='Unity 忽略规则'; basis='来源 github/gitignore 的标准 Unity 忽略规则（去根锚定版）' },
    @{ re='^unity-project/README\.md$'; use='Unity 脚手架说明'; basis='已核验的 Unity 工程起步说明文档' },
    @{ re='^unity-project/Assets/.+\.spriteatlas$'; use='Unity 图集资产'; basis='Unity生成的SpriteAtlas资产（YAML格式）' }
)
# 正常业务文档目录（docs/ 下 .md = 业务文档分类；仍受内容/Git/副本/扫描状态约束）
$businessDocRule = '^docs/.+\.md$'

# 高风险 AI 私有记忆目录名（已知精确清单，高置信证据）
$highRiskDirs = @('.workbuddy','.workbuddy-ai','.qoder','.qoder cn','.claude','.codex','.cursor','.aider','.gemini')
$highRiskDirsLower = @($highRiskDirs | ForEach-Object { $_.ToLowerInvariant() })

# P0-2：未知/变体 AI 工具目录辅助识别（仅作辅助证据，需结合目录结构/文件名/内容，不单独定罪）
# 已知工具目录由 $highRiskDirs 精确覆盖；此处覆盖改名/新增工具/大小写与常见变体。
$aiToolKeywords = 'workbuddy|qoder|claude|codex|cursor|aider|gemini|windsurf|cline|copilot|rooct|kilo|trae|私有记忆'
# 已知非工具的公共点目录：即使含 memory 子段也不得据此判为 AI 私有记忆
$publicDotDirs = @('.github','.git','.vs','.vscode','.tmp','.gradle','.idea','.editorconfig')
# AI 私有记忆常见的承载子目录名（须与工具目录段相邻出现）
$memoryDirNames = @('memory','memories','.memory','context','knowledge','workspacememory','projectmemory','sessionmemory')

# 已知运行配置/缓存/日志路径规则（分类证据，非安全白名单——含知识特征或扫描受限仍升级）
$runtimeConfigRules = @(
    '^\.tmp(/|$)','^\.vs(/|$)','^\.gradle(/|$)',
    '\.log$','(^|/)node_modules(/|$)'
)

# 排除目录：必须按仓库相对路径精确匹配，禁止按 basename 全局排除
$excludedDirRules = @(
    @{ rel='.git'; reason='Git 元数据目录，不读取内容，仅轻量文件名检测' },
    @{ rel='unity-project/Library'; reason='Unity 生成缓存目录，不读取大资源内容' },
    @{ rel='unity-project/Temp'; reason='Unity 临时生成目录，不读取大资源内容' },
    @{ rel='unity-project/Obj'; reason='Unity 编译中间目录，不读取大资源内容' },
    @{ rel='unity-project/Logs'; reason='Unity 日志目录，不读取内容，仅轻量文件名检测' },
    @{ rel='unity-project/UserSettings'; reason='Unity 本地用户设置目录，不读取内容' }
)
$excludedDirMap = @{}
foreach ($rule in $excludedDirRules) { $excludedDirMap[$rule.rel.ToLowerInvariant()] = $rule }

# 受限格式（元数据扫描）
$restrictedExt = @('.db','.sqlite','.sqlite3','.bin','.dat','.zip','.7z','.gz','.tar','.rar','.dll','.exe','.pdb')
# 二进制/美术资源（元数据扫描）
$binaryExt = @('.png','.psd','.fbx','.jpg','.jpeg','.tga','.tif','.tiff','.wav','.mp3','.ogg','.unitypackage')
# 工具上下文/规则文件名（风险证据）
$toolContextNames = @('claude.md','gemini.md','copilot-instructions.md','.cursorrules','.cursorrule','agents.md','codex.md','.windsurfrules','.clinerules','instructions.md','memory.md')

# 项目级"私有记忆"高置信特征词（内容证据之一）
# 只用能明确指向"跨会话项目记忆/知识库"的词组，排除"提交/推送/TODO"等通用开发词，
# 避免把正常业务文档、代码注释、Unity 资产误判为私有记忆（误报控制）。
$knowledgeMarkers = @(
    '跨会话复用','长期项目记忆','项目长期记忆','私有记忆','工具私有记忆',
    '工作日志','跨工具协作上下文','设计裁决清单','决策留档','项目事实来源',
    '公共记忆唯一','本仓库本地运行态','待人工核验的私有','memory/MEMORY.md',
    'decision log','project memory','cross-session memory','private memory store'
)
# 高置信阈值：需命中 2 个以上"专用词组"才算有项目记忆内容特征
$minKnowledgeHits = 2

# C1-5：统一 INFO 门禁表述——所有 INFO（放行）判定共用同一结论措辞，
# 明确"已核验正常文件、仅记录不清理、保留盲区、不作为安全结论"的门禁语义。
$infoGateSuggestion = '已核验为正常项目文件或运行数据，仅记录不清理；保留既有扫描盲区，不作为安全结论或私有记忆违规判定'

# P0-1 误报控制（内容判据，非路径白名单）：
# 实现或描述"扫描器检测规则"本身的正常文件（如扫描器脚本、正式设计文档）会大量出现上述
# 治理词组，这是规则定义语境，不等于在存储私有记忆。命中这些"规则元描述"特征时，
# knowledge 命中仅作为证据记录，不单独定罪；副本/高风险路径/可疑名/扫描状态判据仍照常生效。
$metaRuleMarkers = @(
    '$knowledgemarkers','minknowledgehits','copy-detection-degraded',
    'test-publiccopy','judge-file','判据维度','公共记忆副本检测',
    'guard-public-memory-readonly','白名单与文件分类机制','secondclassrules'
)

# 已知正常项目文件扩展名：仅作为辅助特征，不再让 .md/.txt/.json 等通用扩展名单独决定 INFO
$normalProjectExt = @(
    '.cs','.meta','.asset','.unity','.prefab','.asmdef','.tss','.uss','.uxml','.controller',
    '.anim','.mat','.shader','.compute','.physicMaterial','.terrainlayer','.giparams',
    '.png','.jpg','.jpeg','.psd','.fbx','.tga','.tif','.tiff','.wav','.mp3','.ogg','.miora',
    '.sln','.csproj','.props','.targets'
)
# 超过内容阈值时仍需按 P2 人工核验的文本/未知类型（大图等已知二进制资源走元数据 INFO + 盲区）
$textLikeExt = @('.md','.txt','.json','.yaml','.yml','.xml','.toml','.ini','.log','.csv','.tsv')

function Normalize-RelPath {
    param([string]$Rel)
    return (($Rel -replace '\\','/') -replace '/+','/')
}

function Test-FirstClassPath {
    param([string]$Rel)
    $r = (Normalize-RelPath $Rel).ToLowerInvariant()
    return (($firstClassLower.ContainsKey($r)) -or ($r -match $firstClassDateRegex))
}

function Test-SecondClassRule {
    param([string]$Rel)
    $r = Normalize-RelPath $Rel
    foreach ($rule in $secondClassRules) { if ($r -match $rule.re) { return $rule } }
    return $null
}

function Test-AiToolDirSegment {
    param([string]$Seg)
    $s = $Seg.ToLowerInvariant()
    # 公共点目录（.github/.git/.vs/.tmp 等）永不作为 AI 工具目录证据
    if ($publicDotDirs -contains $s) { return $false }
    # 已知精确清单（大小写不敏感）
    foreach ($d in $highRiskDirsLower) { if ($s -eq $d) { return $true } }
    # 变体识别：以点开头且含已知 AI 工具关键词（workbuddy2 / .qoder-cn / .claude-backup 等）
    if ($s.StartsWith('.') -and ($s -match $aiToolKeywords)) { return $true }
    # 未知 AI 工具目录弱特征：以点开头的未知目录（非公共点目录）。
    # 单独不足以定罪；在 Test-HighRiskPath 中必须再与 memory 类子目录相邻才升级，
    # 因此公共 .github/、.vs/ 等已在上方排除，Unity Runtime/Memory（非点开头）不命中。
    if ($s.StartsWith('.') -and $s.Length -gt 1) { return $true }
    return $false
}

function Test-HighRiskDirName {
    param([string]$Name)
    $n = $Name.ToLowerInvariant()
    foreach ($d in $highRiskDirsLower) { if ($n -eq $d) { return $true } }
    if ($publicDotDirs -contains $n) { return $false }
    # 变体目录名：点开头 + AI 工具关键词（用于深度扫描判定，仍为辅助证据）
    if ($n.StartsWith('.') -and ($n -match $aiToolKeywords)) { return $true }
    return $false
}

function Test-HighRiskPath {
    param([string]$Rel)
    $r = Normalize-RelPath $Rel
    $segments = @($r -split '/' | Where-Object { $_ })
    # 1) 已知/变体工具目录段命中（保留原有任意层级匹配）
    for ($i=0; $i -lt $segments.Count; $i++) {
        if (Test-AiToolDirSegment $segments[$i]) {
            # 2) 泛化判定：工具目录必须在路径中出现"memory 类子目录"或"工具上下文文件名"才算高置信；
            #    但已知精确清单目录（.workbuddy/.qoder/.claude 等）保持原有高置信，不额外设门槛。
            $isKnown = $false
            $segLower = $segments[$i].ToLowerInvariant()
            foreach ($d in $highRiskDirsLower) { if ($segLower -eq $d) { $isKnown = $true } }
            if ($isKnown) { return $true }
            # 变体：要求其后继段中存在 memory 类子目录名，才算高风险（防止 .workbuddy-notes 之类误报）
            for ($j=$i+1; $j -lt $segments.Count; $j++) {
                $child = $segments[$j].ToLowerInvariant() -replace '[^a-z]',''
                foreach ($mn in $memoryDirNames) { if ($child -eq $mn) { return $true } }
            }
        }
    }
    # 3) 已知工具上下文/规则文件名（如 CLAUDE.md、.cursorrules）作为路径证据
    $last = if ($segments.Count) { $segments[$segments.Count-1].ToLowerInvariant() } else { '' }
    if ($toolContextNames -contains $last) { return $true }
    return $false
}

# 设计 §4 1a（A 裁决批准）：已知 AI 私有记忆目录路径判定（只看目录段，不看文件名）。
# 命中时不读取文件正文，仅按路径与类型报告，避免扫描器接触私有记忆内容。
# 边界：仅精确清单 $highRiskDirs 与"点开头+AI 工具关键词"变体；不含 publicDotDirs，
#       也不含"任意点开头未知目录"弱特征，以控制误报。文件名命中（如 memory.md）不走此通道。
function Test-KnownPrivateMemoryPath {
    param([string]$Rel)
    $r = Normalize-RelPath $Rel
    $segments = @($r -split '/' | Where-Object { $_ })
    if ($segments.Count -lt 2) { return $false }   # 最后一段是文件名，无目录段则不命中
    for ($i=0; $i -lt ($segments.Count - 1); $i++) {
        $d = $segments[$i].ToLowerInvariant()
        foreach ($known in $highRiskDirsLower) { if ($d -eq $known) { return $true } }
        if ($d.StartsWith('.') -and ($d -match $aiToolKeywords)) { return $true }
    }
    return $false
}

function Get-ExcludedDirRule {
    param([string]$Rel)
    $r = (Normalize-RelPath $Rel).ToLowerInvariant()
    if ($excludedDirMap.ContainsKey($r)) { return $excludedDirMap[$r] }
    return $null
}

# ---------- 工具函数 ----------
function Test-AnyMatch {
    param([string]$Value, [string[]]$Patterns)
    foreach ($p in $Patterns) { if ($Value -match $p) { return $true } }
    return $false
}

function Get-Rel {
    param([string]$Full)
    $r = $Full.Substring($repoRoot.Length)
    $r = $r.TrimStart([char]'\',[char]'/')
    return ($r -replace '\\','/')
}

# 设计 §5/§12（B 裁决批准）：真实文件系统路径边界保护（fail-closed）。
# 仅靠字符串 ".." 无法证明路径不越界：符号链接 / junction / mount point 等 reparse point
# 可指向工程根之外，且 GetFullPath 本身不解析链接目标。本函数以三重条件判断：
#   1) GetFullPath 规范化绝对路径（消除 ./.. 与冗余分隔符）；
#   2) 规范化后必须位于工程根之内（Windows 大小写不敏感， OrdinalIgnoreCase）；
#   3) 路径对象不得带 ReparsePoint 属性（覆盖 symlink / junction / mount point 等）。
# 任何无法安全确认的情况一律返回 safe=$false，由调用方跳过正文读取并登记盲区/未扫描范围。
function Test-RealPathBoundary {
    param([string]$Full)

    $result = [PSCustomObject]@{ safe=$false; reason=''; kind='' }

    # 1) + 2) 规范化 + 工程根边界
    try {
        $fullNorm = [System.IO.Path]::GetFullPath($Full)
        $rootNorm = [System.IO.Path]::GetFullPath($stats.repoPath)
        $rootTrim = $rootNorm.TrimEnd([char]'\',[char]'/')
        $rootWithSep = $rootTrim + [System.IO.Path]::DirectorySeparatorChar
        $isSelf = [string]::Equals($fullNorm, $rootTrim, [System.StringComparison]::OrdinalIgnoreCase)
        $isUnder = $fullNorm.StartsWith($rootWithSep, [System.StringComparison]::OrdinalIgnoreCase)
        if (-not ($isSelf -or $isUnder)) {
            $result.kind = 'outside-root'
            $result.reason = "规范化路径位于工程根之外：$fullNorm"
            return $result
        }
    } catch {
        $result.kind = 'normalize-failed'
        $result.reason = "路径规范化失败：$($_.Exception.Message)"
        return $result
    }

    # 3) reparse point（符号链接 / junction / mount point）
    try {
        $fi = Get-Item -LiteralPath $Full -Force -ErrorAction Stop
        if (($fi.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
            $linkType = 'unknown'
            if ($fi.PSObject.Properties['LinkType']) { $linkType = "$($fi.LinkType)" }
            $result.kind = 'reparse-point'
            $result.reason = "路径为 reparse point（LinkType=$linkType），目标可能指向工程根之外：$Full"
            return $result
        }
    } catch {
        $result.kind = 'stat-failed'
        $result.reason = "无法读取路径属性以确认边界：$($_.Exception.Message)"
        return $result
    }

    # 设计 §5/§12（B 裁决批准）父目录链边界检查（纵深防御）：
    # GetFullPath 仅做词法规范化，不解析符号链接 / junction / mount point。若 $Full 的任一
    # 祖先目录（上溯至工程根）为 reparse point 或越出工程根，则读取正文会跟随链接越界，
    # 即使目标本身属性正常。此处在读取入口独立校验父目录链，消除"只检查目标、不检查父目录"
    # 的缺口；任何无法安全确认的情况一律 fail-closed。不改变 P0/P1/P2 判定契约。
    try {
        $rootFull = [System.IO.Path]::GetFullPath($stats.repoPath).TrimEnd([char]'\',[char]'/')
        $rootWithSep = $rootFull + [System.IO.Path]::DirectorySeparatorChar
        # 设计 §5/§12（B 裁决批准）：输入恰为工程根本身（isSelf=true）时，其父目录天然位于工程根之外，
        # 属于正常情况，不应判为 parent-outside-root。此处短路跳过父目录链检查：
        #   1) 目标自身的 ReparsePoint 检查已在上方 §3 独立执行，不被跳过；
        #   2) 根外路径在第一段 outside-root 判定即返回，isSelf 不可能为 true，不放行；
        #   3) 普通文件 isSelf=false，父目录链校验照常执行，不被削弱。
        if ($isSelf) {
            $result.safe = $true
            $result.reason = '工程根目录本身：根边界与根自身 reparse 检查已通过，父目录链不适用'
            return $result
        }
        $cursor = [System.IO.Path]::GetDirectoryName($fullNorm)
        while (-not [string]::IsNullOrEmpty($cursor)) {
            $cursorTrim = $cursor.TrimEnd([char]'\',[char]'/')
            if ([string]::Equals($cursorTrim, $rootFull, [System.StringComparison]::OrdinalIgnoreCase)) { break }
            if (-not $cursorTrim.StartsWith($rootWithSep, [System.StringComparison]::OrdinalIgnoreCase)) {
                $result.kind = 'parent-outside-root'
                $result.reason = "祖先目录越出工程根：$cursor"
                return $result
            }
            $dirItem = Get-Item -LiteralPath $cursor -Force -ErrorAction Stop
            if (($dirItem.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
                $result.kind = 'parent-reparse-point'
                $result.reason = "祖先目录为 reparse point（链接越界风险）：$cursor"
                return $result
            }
            $cursor = [System.IO.Path]::GetDirectoryName($cursor)
        }
    } catch {
        $result.kind = 'parent-stat-failed'
        $result.reason = "无法校验祖先目录边界：$($_.Exception.Message)"
        return $result
    }

    $result.safe = $true
    $result.reason = '规范化路径位于工程根内且非 reparse point（含父目录链校验）'
    return $result
}

function Get-GitStateMap {
    # 只读采集 Git 七态；失败时结构化记录，不静默吞掉
    $map = @{}
    try {
        $isRepo = (& git -C $repoRoot rev-parse --is-inside-work-tree 2>$null)
        if ($LASTEXITCODE -ne 0 -or "$isRepo".Trim() -ne 'true') {
            Add-ScanError 'git-info-unavailable' $repoRoot 'git rev-parse 未返回有效仓库状态' 'Git 状态仅能作为辅助证据；不据此判定文件安全' | Out-Null
            return $map
        }
        $stats.branch = (& git -C $repoRoot branch --show-current 2>$null).Trim()
        if ($LASTEXITCODE -ne 0) { Add-ScanError 'git-info-unavailable' $repoRoot 'git branch --show-current 失败' '分支信息可能缺失' | Out-Null }

        $tracked = @(& git -C $repoRoot ls-files -z 2>$null | ForEach-Object { $_ -split "`0" } | Where-Object { $_ })
        if ($LASTEXITCODE -ne 0) { Add-ScanError 'git-info-unavailable' $repoRoot 'git ls-files 失败' '已跟踪状态可能缺失' | Out-Null }
        foreach ($t in $tracked) { if (-not $map.ContainsKey($t)) { $map[$t] = [System.Collections.Generic.HashSet[string]]::new() }; [void]$map[$t].Add('tracked') }

        # 已跟踪但被忽略规则覆盖：status 不会把已跟踪文件列为 ignored，必须用 ls-files -ci 单独识别
        $ignoredTracked = @(& git -C $repoRoot ls-files -ci --exclude-standard -z 2>$null | ForEach-Object { $_ -split "`0" } | Where-Object { $_ })
        if ($LASTEXITCODE -ne 0) { Add-ScanError 'git-info-unavailable' $repoRoot 'git ls-files -ci 失败' '已跟踪但被忽略状态可能缺失' | Out-Null }
        foreach ($i in $ignoredTracked) {
            if (-not $map.ContainsKey($i)) { $map[$i] = [System.Collections.Generic.HashSet[string]]::new() }
            [void]$map[$i].Add('ignored')
            [void]$map[$i].Add('tracked-but-ignored')
        }

        # 统一解析 status 的 XY 双字符状态；-z 下 R/C 的旧路径与新路径是相邻两条记录
        $statusText = (& git -C $repoRoot status --porcelain=v1 --ignored=matching -z 2>$null | Out-String)
        if ($LASTEXITCODE -ne 0) { Add-ScanError 'git-info-unavailable' $repoRoot 'git status --porcelain 失败' 'Git 七态信息可能缺失' | Out-Null }
        $parts = @($statusText -split "`0" | Where-Object { $_ })
        for ($idx = 0; $idx -lt $parts.Count; $idx++) {
            $entry = $parts[$idx]
            if ($entry.Length -lt 4) { continue }
            $code = $entry.Substring(0,2)
            $p = $entry.Substring(3)
            $x = $code[0]
            $y = $code[1]

            if ($x -eq 'R' -or $x -eq 'C' -or $y -eq 'R' -or $y -eq 'C') {
                # git status --porcelain -z 的重命名/复制记录顺序为：新路径\0旧路径\0
                $newPath = $p
                $idx++
                if ($idx -ge $parts.Count) {
                    Add-ScanError 'git-status-parse-failed' $newPath '重命名/复制状态缺少第二个路径' '旧路径关系未能完整保留' | Out-Null
                    break
                }
                $oldPath = $parts[$idx]
                if (-not $map.ContainsKey($oldPath)) { $map[$oldPath] = [System.Collections.Generic.HashSet[string]]::new() }
                [void]$map[$oldPath].Add('renamed-old')
                [void]$map[$oldPath].Add("renamed-from=$newPath")
                if ($x -ne ' ') { [void]$map[$oldPath].Add('staged'); [void]$map[$oldPath].Add('deleted-from-index') }
                if ($y -ne ' ') { [void]$map[$oldPath].Add('worktree-modified') }

                if (-not $map.ContainsKey($newPath)) { $map[$newPath] = [System.Collections.Generic.HashSet[string]]::new() }
                [void]$map[$newPath].Add('renamed-new')
                [void]$map[$newPath].Add("renamed-to=$oldPath")
                if ($x -ne ' ') { [void]$map[$newPath].Add('staged') }
                if ($y -eq 'R' -or $y -eq 'C') { [void]$map[$newPath].Add('worktree-modified') }
                continue
            }

            if (-not $map.ContainsKey($p)) { $map[$p] = [System.Collections.Generic.HashSet[string]]::new() }
            if ($code -eq '??') { [void]$map[$p].Add('untracked'); continue }
            if ($y -eq 'M') { [void]$map[$p].Add('worktree-modified') }
            if ($x -eq 'D' -or $y -eq 'D') { [void]$map[$p].Add('deleted') }
            if ($x -ne ' ' -and $x -ne '?' -and $x -ne '!') { [void]$map[$p].Add('staged') }
            if ($x -eq '!') { [void]$map[$p].Add('ignored') }
        }
    } catch {
        Add-ScanError 'git-info-unavailable' $repoRoot $_.Exception.Message 'Git 状态仅能作为辅助证据；不据此判定文件安全' | Out-Null
    }
    return $map
}

function Read-ScanText {
    param([string]$Full)
    # BOM 感知 + 严格 UTF-8 解码；区分读取失败与解码失败，合法 U+FFFD 字面量不再误判。
    $bytes = $null
    try {
        $bytes = [System.IO.File]::ReadAllBytes($Full)
    } catch {
        return [PSCustomObject]@{ ok=$false; text=$null; enc='read-failed'; error=$_.Exception.Message }
    }
    try {
        if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
            return [PSCustomObject]@{ ok=$true; text=[System.Text.Encoding]::UTF8.GetString($bytes,3,$bytes.Length-3); enc='utf-8-bom'; error=$null }
        }
        if ($bytes.Length -ge 2 -and $bytes[0] -eq 0xFF -and $bytes[1] -eq 0xFE) {
            return [PSCustomObject]@{ ok=$true; text=[System.Text.Encoding]::Unicode.GetString($bytes,2,$bytes.Length-2); enc='utf-16le-bom'; error=$null }
        }
        if ($bytes.Length -ge 2 -and $bytes[0] -eq 0xFE -and $bytes[1] -eq 0xFF) {
            return [PSCustomObject]@{ ok=$true; text=[System.Text.Encoding]::BigEndianUnicode.GetString($bytes,2,$bytes.Length-2); enc='utf-16be-bom'; error=$null }
        }
        $strictUtf8 = New-Object System.Text.UTF8Encoding($false,$true)
        return [PSCustomObject]@{ ok=$true; text=$strictUtf8.GetString($bytes); enc='utf-8-strict'; error=$null }
    } catch {
        return [PSCustomObject]@{ ok=$false; text=$null; enc='decode-failed'; error=$_.Exception.Message }
    }
}

function Get-ContentInfo {
    param([string]$Full, [string]$Rel, [int]$Limit)
    # 返回：状态 + 内容（受限/二进制/超限不读全文）
    $out = [ordered]@{ state='full'; text=$null; reason=$null; size=0; enc=$null; knowledgeHits=0; toolContext=$false }
    try {
        $fi = Get-Item -LiteralPath $Full -Force -ErrorAction Stop
        $out.size = $fi.Length
        if ($fi.Length -gt $Limit) {
            $out.state='over-size'; $out.reason="size=$($fi.Length)>$Limit"; return $out
        }
        $ext = [System.IO.Path]::GetExtension($Full).ToLowerInvariant()
        if ($restrictedExt -contains $ext -or $binaryExt -contains $ext) {
            $out.state='restricted'; $out.reason="extension=$ext (binary/db/compressed, metadata-only)"; return $out
        }
        # 读取文本（BOM 感知 + 严格 UTF-8）
        $decoded = Read-ScanText $Full
        $out.enc = $decoded.enc
        if (-not $decoded.ok -or $null -eq $decoded.text) {
            $out.state='unparseable'; $out.reason="编码无法可靠解析：$($decoded.error)"
            $category = if ($decoded.enc -eq 'read-failed') { 'file-read-failed' } else { 'file-parse-failed' }
            Add-ScanError $category $Rel $decoded.error '内容未完整扫描；不得按 INFO 或安全文件处理' | Out-Null
            return $out
        }
        $txt = $decoded.text
        $lower = $txt.ToLowerInvariant()
        $hits = 0
        foreach ($mk in $knowledgeMarkers) { if ($lower.Contains($mk.ToLowerInvariant())) { $hits++ } }
        $out.knowledgeHits = $hits
        $nameLower = [System.IO.Path]::GetFileName($Full).ToLowerInvariant()
        if ($toolContextNames -contains $nameLower) { $out.toolContext = $true }
        $out.text = $txt
        return $out
    } catch {
        $out.state='unparseable'; $out.reason=$_.Exception.Message
        Add-ScanError 'file-read-failed' $Rel $_.Exception.Message '内容未完整扫描；不得按 INFO 或安全文件处理' | Out-Null
        return $out
    }
}

function Register-ContentScanState {
    param([string]$Rel, $ContentInfo)
    switch ($ContentInfo.state) {
        'full'        { $stats.fullyScanned++ }
        'over-size'   {
            $stats.overSizeLimit++; $stats.metadataScanned++
            $blindSpots.Add([PSCustomObject]@{ path=$Rel; reason="超过内容扫描阈值，未读取正文：$($ContentInfo.reason)" }) | Out-Null
        }
        'restricted'  {
            $stats.metadataScanned++
            $blindSpots.Add([PSCustomObject]@{ path=$Rel; reason="受限格式，未解析内容：$($ContentInfo.reason)" }) | Out-Null
        }
        'unparseable' {
            $stats.unparseable++; $stats.notScanned++
            $blindSpots.Add([PSCustomObject]@{ path=$Rel; reason="无法解析：$($ContentInfo.reason)" }) | Out-Null
        }
        default       { $stats.notScanned++ }
    }
}

# C3：三种方法统一的结构化状态构造器。
# state: ok（算出指纹）/ not-applicable（正文无可比对单元，非失败）/ failed（方法异常/降级）
# C3-B 修正：新增 applicability（适用性）与 reason（not-applicable 的确定性原因）字段，
# 使 not-applicable 必须"状态+reason 均合法且有事实依据"才能被排除出比较组合。
function New-MethodState {
    param([string]$Method,[string]$State,$Value,[string]$Error,[bool]$Injected,[string]$Applicability=$null,[string]$Reason=$null)
    $app = if ($Applicability) { $Applicability } elseif ($State -eq 'ok') { 'applicable' } elseif ($State -eq 'not-applicable') { 'not-applicable' } else { 'unknown' }
    return [PSCustomObject][ordered]@{ method=$Method; state=$State; value=$Value; error=$Error; injected=[bool]$Injected; applicability=$app; reason=$Reason }
}

# C3-B：not-applicable 合法 reason 白名单——仅这些确定性原因允许排除比较组合
$validNAReasons = @('normalized-input-empty','no-paragraph-unit','method-unsupported-filetype')

# C3-B：双侧确定性适用性判定 → comparable / excluded-valid / blocking
#   comparable     : state=ok 且 applicability=applicable 且 value 非空（可产生有效比较）
#   excluded-valid : state=not-applicable 且 applicability=not-applicable 且 reason 合法
#                    （仅"合法且与事实相符"的 not-applicable 才允许排除组合）
#   blocking       : failed / not-evaluated / 未知状态 / applicability 缺失或非法 /
#                    reason 缺失、非法或与实际输入不符 —— 一律阻断 no-match-complete
function Get-MethodStatus {
    param($MState)
    if ($null -eq $MState) { return 'blocking' }
    $st = [string]$MState.state
    $app = [string]$MState.applicability
    $reason = [string]$MState.reason
    if ($st -eq 'ok' -and $app -eq 'applicable' -and $null -ne $MState.value) { return 'comparable' }
    if ($st -eq 'not-applicable' -and $app -eq 'not-applicable' -and ($validNAReasons -contains $reason)) { return 'excluded-valid' }
    return 'blocking'
}

function Get-Sha256 {
    param([string]$Full,[string]$Rel = '')
    try {
        $h = (Get-FileHash -LiteralPath $Full -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
        return (New-MethodState 'sha256' 'ok' $h $null $false)
    } catch {
        Add-ScanError 'hash-failed' $Rel $_.Exception.Message 'SHA256 指纹缺失，副本检测能力下降' | Out-Null
        Register-ActualCopyDegradation
        return (New-MethodState 'sha256' 'failed' $null $_.Exception.Message $false)
    }
}

function Get-NormHash {
    param([string]$Text,[string]$Rel = '')
    $injected = Test-CopyMethodInjected 'norm'
    try {
        if ($injected) { throw 'injected normalization failure (test)' }
        $n = $Text -replace "`r`n","`n" -replace "[ \t]+"," " -replace "\s*\n\s*","`n"
        $n = $n.Trim().ToLowerInvariant()
        if ([string]::IsNullOrEmpty($n)) { return (New-MethodState 'normHash' 'not-applicable' $null $null $false 'not-applicable' 'normalized-input-empty') }
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($n)
        $sha = [System.Security.Cryptography.SHA256]::Create()
        try { $v = ([System.BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-','').ToLowerInvariant() } finally { $sha.Dispose() }
        return (New-MethodState 'normHash' 'ok' $v $null $false)
    } catch {
        # 保留既有 category/impact 文本（H02–H04 回归依赖），并附结构化来源标记。
        Add-ScanError 'copy-detection-degraded' $Rel "规范化哈希计算异常：$($_.Exception.Message)" '公共副本检测能力下降（规范化指纹不可用）；不得据此判定文件安全' | Out-Null
        $stats.copyDetectionDegraded++
        if (-not $injected) { Register-ActualCopyDegradation }
        return (New-MethodState 'normHash' 'failed' $null $_.Exception.Message $injected)
    }
}

function Get-ParaHashes {
    param([string]$Text,[string]$Rel = '')
    $injected = Test-CopyMethodInjected 'para'
    $set = [System.Collections.Generic.HashSet[string]]::new()
    try {
        if ($injected) { throw 'injected paragraph-hash failure (test)' }
        $paras = $Text -split "`r?`n`r?`n|`n`n"
        foreach ($p in $paras) {
            $pn = ($p -replace "[ \t`r`n]+"," ").Trim().ToLowerInvariant()
            if ($pn.Length -lt 40) { continue }
            $bytes = [System.Text.Encoding]::UTF8.GetBytes($pn)
            $sha = [System.Security.Cryptography.SHA256]::Create()
            try { [void]$set.Add(([System.BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-','').ToLowerInvariant()) } finally { $sha.Dispose() }
        }
        $pstate = if ($set.Count -eq 0) { 'not-applicable' } else { 'ok' }
        $preason = if ($set.Count -eq 0) { 'no-paragraph-unit' } else { $null }
        return (New-MethodState 'paragraphHashes' $pstate $set $null $false $null $preason)
    } catch {
        Add-ScanError 'copy-detection-degraded' $Rel "段落哈希计算异常：$($_.Exception.Message)" '公共副本检测能力下降（段落指纹不完整）；不得据此判定文件安全' | Out-Null
        $stats.copyDetectionDegraded++
        if (-not $injected) { Register-ActualCopyDegradation }
        return (New-MethodState 'paragraphHashes' 'failed' $set $_.Exception.Message $injected)
    }
}

function New-Finding {
    param($Rel,$Classification,$Risk,$Basis,$ScanState,$GitState,$Reason,$Suggestion,$NeedReview,$Extra)
    $f = [ordered]@{
        path=$Rel; classification=$Classification; riskLevel=$Risk; scanStatus=$ScanState; gitState=$GitState
        basis=@($Basis); reason=$Reason; needsManualReview=[bool]$NeedReview; suggestion=$Suggestion
    }
    if ($Extra) { foreach ($k in $Extra.Keys) { $f[$k] = $Extra[$k] } }
    return [PSCustomObject]$f
}

function Add-Finding {
    param($Rel,$Classification,$Risk,$Basis,$ScanState,$GitState,$Reason,$Suggestion,$NeedReview,$Extra)
    $f = New-Finding -Rel $Rel -Classification $Classification -Risk $Risk -Basis $Basis -ScanState $ScanState -GitState $GitState -Reason $Reason -Suggestion $Suggestion -NeedReview $NeedReview -Extra $Extra
    $findings.Add($f)
    switch ($Risk) { 'P0' { $stats.p0++ } 'P1' { $stats.p1++ } 'P2' { $stats.p2++ } default { $stats.info++ } }
}

# ---------- Git 状态采集 ----------
$gitMap = Get-GitStateMap
if (-not $stats.branch) { $stats.branch = '(non-git or unknown)' }

# 已删除的已跟踪文件：文件不在工作区，无法内容扫描；按未扫描 P2 记录，不自动恢复
foreach ($p in $gitMap.Keys) {
    if ($gitMap[$p].Contains('deleted')) {
        $fullDeleted = Join-Path $repoRoot ($p -replace '/',[System.IO.Path]::DirectorySeparatorChar)
        if (-not (Test-Path -LiteralPath $fullDeleted)) {
            $relDeleted = $p -replace '\\','/'
            Add-Finding $relDeleted 'unclassified' 'P2' @('Git 状态：deleted；文件已不在工作区，无法扫描内容') 'not-scanned' 'deleted' 'deleted-file-not-scannable' '人工核验删除是否预期；扫描器不自动恢复或回滚' $true $null
        }
    }
}

# ---------- 公共记忆基线（C3-B 修正：E_req 必需基线 / E_opt 可选来源 / 配置模板） ----------
# 不扩大基线来源范围、不改变目录排除规则或主扫描遍历上限。
$baseline = [System.Collections.Generic.List[object]]::new()
# 配置模板：跨项目通用、非项目私有知识，明确排除，不进预期集合、不报缺失、不作为副本基线来源。
# 注意：这些文件本身仍照常扫描，知识特征等判据不受影响。
$configTemplateNames = @('.gitignore','.gitattributes','.editorconfig')
function Add-Baseline {
    param([string]$Rel,[string]$Full)
    # 设计 §11.3/§14（B、C 裁决批准）统一安全入口：在任何 Get-Sha256 / Get-FileHash / Read-ScanText 之前
    # 先做真实路径边界校验（Test-RealPathBoundary 含父目录链 + reparse point 检测）。
    # E_req（固定白名单治理文件）与 E_opt（memory/*.md 枚举）两类来源均经此入口，故
    # memory/ 目录本身若为 junction/symlink 亦由父目录链校验覆盖。
    # 不安全时：不算哈希、不读正文、不跟随链接、不构建有效基线指纹；登记盲区 + 未扫描
    # 范围（kind=baseline-boundary-unsafe-*），并传播基线发现不完整，禁止误判 no-match-complete。
    $blBoundary = Test-RealPathBoundary $Full
    if (-not $blBoundary.safe) {
        $stats.metadataScanned++
        $blReason = "基线来源路径边界不安全：$($blBoundary.reason)"
        Add-UnscannedRange $Rel "基线构建边界不安全，未读取正文/未计算哈希/未建立有效基线：$($blBoundary.reason)" "baseline-boundary-unsafe-$($blBoundary.kind)" | Out-Null
        $blindSpots.Add([PSCustomObject]@{ path=$Rel; reason="基线边界保护（baseline-boundary-unsafe-$($blBoundary.kind)）：未读取正文、未计算哈希、未建立有效基线指纹；$($blBoundary.reason)" }) | Out-Null
        Add-ScanError 'baseline-boundary-unsafe' $Rel $blReason '该基线未建立，副本检测覆盖不完整，禁止 no-match-complete' | Out-Null
        Register-ActualCopyDegradation
        $stats.baselineMethodFailed += 3
        $stats.baselineDiscoveryComplete = $false
        return
    }
    # 三个方法独立执行：逐个 try/catch，任一失败不阻断其余方法（C3-3）。
    $shaState  = Get-Sha256  $Full $Rel
    $normState = $null; $paraState = $null
    $decoded = $null
    try { $decoded = Read-ScanText $Full } catch { $decoded = $null }
    if ($null -ne $decoded -and $decoded.ok -and $decoded.text) {
        $normState = Get-NormHash  $decoded.text $Rel
        $paraState = Get-ParaHashes $decoded.text $Rel
    } else {
        $errMsg = if ($null -ne $decoded) { $decoded.error } else { '基线读取异常' }
        Add-ScanError 'baseline-decode-failed' $Rel $errMsg '公共副本基线缺少该文件的三方法指纹；副本检测覆盖率下降' | Out-Null
        # C3-7 + 重点检查：基线降级必须传播——记入全局实际降级，并作为该基线的失败状态
        Register-ActualCopyDegradation
        $stats.baselineMethodFailed += 2
        $normState = New-MethodState 'normHash' 'failed' $null $errMsg $false 'unknown' $null
        $paraState = New-MethodState 'paragraphHashes' 'failed' $null $errMsg $false 'unknown' $null
    }
    # 逐基线记录三方法状态（C3-2）
    $baseline.Add([PSCustomObject]@{
        rel=$rel
        methods=[ordered]@{ sha256=$shaState; normHash=$normState; paragraphHashes=$paraState }
    })
}

# --- E_req：按 $firstClass 来源规则构建"预期路径集合"，不以 Test-Path 为前提（修正 E1 矛盾） ---
# 步骤1：构建预期集合（仅排除配置模板，不读磁盘）
$expectedRequired = [System.Collections.Generic.List[string]]::new()
foreach ($rel in $firstClass) {
    $baseName = ([System.IO.Path]::GetFileName($rel)).ToLowerInvariant()
    if ($configTemplateNames -contains $baseName) { continue }   # 配置模板明确排除，不进预期集合
    $expectedRequired.Add($rel)
}
# 步骤2：独立检查每个预期必需基线的存在性与构建结果；缺失/失败记 baseline-missing 并阻断完整性
foreach ($rel in $expectedRequired) {
    $full = Join-Path $repoRoot ($rel -replace '/',[System.IO.Path]::DirectorySeparatorChar)
    if (Test-Path -LiteralPath $full -PathType Leaf) {
        Add-Baseline $rel $full
    } else {
        Add-ScanError 'baseline-missing' $rel '必需基线（E_req）路径不存在' '必需基线缺失，副本检测发现完整性无法证明，禁止 no-match-complete' | Out-Null
        $stats.baselineRequiredMissing++
        Register-ActualCopyDegradation
        $stats.baselineDiscoveryComplete = $false
    }
}

# --- E_opt：memory/*.md 可选来源——枚举成功但空 ≠ 枚举失败（E1-3） ---
$memDir = Join-Path $repoRoot 'memory'
if (Test-Path -LiteralPath $memDir -PathType Container) {
    # 设计 §11.3/§14（B、C 裁决批准）：memory/ 目录本身先做真实路径边界检查（含父目录链 + reparse point）。
    # 防止 Get-ChildItem 跟随 junction/symlink 将 E_opt 枚举引向工程外；不安全则整段跳过。
    $memDirBoundary = Test-RealPathBoundary $memDir
    $memFiles = $null
    $enumFailed = $false
    if (-not $memDirBoundary.safe) {
        $enumFailed = $true
        Add-UnscannedRange 'memory/' "E_opt memory 目录边界不安全，跳过枚举：$($memDirBoundary.reason)" "baseline-boundary-unsafe-$($memDirBoundary.kind)" | Out-Null
        $blindSpots.Add([PSCustomObject]@{ path='memory/'; reason="E_opt memory 目录边界保护（baseline-boundary-unsafe-$($memDirBoundary.kind)）：未枚举、未读取正文；$($memDirBoundary.reason)" }) | Out-Null
        Add-ScanError 'baseline-boundary-unsafe' 'memory/' "E_opt memory 目录边界不安全：$($memDirBoundary.reason)" 'memory 来源未枚举，基线发现完整性无法证明，禁止 no-match-complete' | Out-Null
        $stats.baselineEnumFailure++
        Register-ActualCopyDegradation
        $stats.baselineDiscoveryComplete = $false
    } else {
        try {
            $memFiles = @(Get-ChildItem -LiteralPath $memDir -File -Filter '*.md' -ErrorAction Stop)
        } catch {
            $enumFailed = $true
            Add-ScanError 'baseline-enum-failed' 'memory/' "E_opt 枚举失败：$($_.Exception.Message)" 'memory 来源枚举失败，基线发现完整性无法证明，禁止 no-match-complete' | Out-Null
            $stats.baselineEnumFailure++
            Register-ActualCopyDegradation
            $stats.baselineDiscoveryComplete = $false
        }
    }
    # 枚举成功（含"成功但零文件"）：逐个纳入；不因零文件报缺失（E1-3）
    if (-not $enumFailed -and $null -ne $memFiles) {
        foreach ($mf in $memFiles) {
            $rel = Get-Rel $mf.FullName
            if ($firstClass -contains $rel) { continue }   # 已在 E_req（如 memory/MEMORY.md），避免重复
            Add-Baseline $rel $mf.FullName
        }
    }
}
# 目录不存在：可选来源不可用，按既有行为不报缺失、不阻断（不改变来源范围）。

# ---------- 副本检测（C3：三方法独立 + 结构化状态 + 四态判定） ----------
# 四态：confirmed-copy / no-match-complete / indeterminate / not-evaluated
#  - confirmed-copy      ：至少一种方法出现强匹配（sha256-identical / normalized-identical）
#  - no-match-complete   ：所有适用方法与所有基线均完成比较且无匹配（基线降级时禁止此态）
#  - indeterminate       ：存在方法失败/基线降级/部分未评估 → 无法判定无副本 → P2
#  - not-evaluated       ：目标无正文可比（如受限/超限/不可解析），未进入比较链
function New-NotEvaluatedCopyEval {
    param([string]$Reason)
    $naState = [ordered]@{ sha256='not-evaluated'; normHash='not-evaluated'; paragraphHashes='not-evaluated' }
    return [PSCustomObject][ordered]@{
        verdict='not-evaluated'; risk='INFO'; reason=$Reason
        targetMethods=$naState; targetStatus=$naState
        methods=[ordered]@{}; comparisons=@(); methodReasons=[ordered]@{}
        type=$null; source=$null; range=$null; ratio=0.0
        matchType=$null; matchSource=$null; matchRange=$null; similarity=0.0
        evaluatedMethods=0; comparableBaselines=0; failedMethods=0; degradedBaselines=0
        # C3-B：覆盖率与完整性字段（not-evaluated 场景显式给出，保持字段语义一致）
        requiredPairs=0; completedPairs=0; coverageComplete=$false
        targetBlocking=$false; baselineBlocking=$false; duplicateComparison=$false
        discoveryComplete=[bool]$stats.baselineDiscoveryComplete
        # C3-A：降级明细（无评估时显式空数组）
        degradedMethods=@(); degradedTargets=@()
    }
}

function Test-PublicCopy {
    param([string]$Full,[string]$Text,[string]$Rel = '')

    # 三方法独立执行：各自 try/catch，互不阻断（C3-3）
    $mSha  = Get-Sha256     $Full $Rel
    $mNorm = Get-NormHash   $Text $Rel
    $mPara = Get-ParaHashes $Text $Rel
    $targetMethods = [ordered]@{ sha256=$mSha.state; normHash=$mNorm.state; paragraphHashes=$mPara.state }

    # C3-B：目标侧确定性适用性判定（comparable / excluded-valid / blocking）
    $targetStatus = [ordered]@{}
    $targetStatus['sha256']  = Get-MethodStatus $mSha
    $targetStatus['normHash'] = Get-MethodStatus $mNorm
    $targetStatus['paragraphHashes'] = Get-MethodStatus $mPara

    $methods = [ordered]@{}
    foreach ($ms in @($mSha,$mNorm,$mPara)) {
        $methods[$ms.method] = [PSCustomObject][ordered]@{
            state=$ms.state; injected=[bool]$ms.injected
            applicability=[string]$ms.applicability; reason=$ms.reason
            methodStatus=$targetStatus[$ms.method]
            fingerprint= if ($ms.method -eq 'paragraphHashes' -and $ms.state -eq 'ok') { "set:count=$($ms.value.Count)" } elseif ($null -ne $ms.value) { [string]$ms.value } else { $null }
        }
    }

    $comparisons = [System.Collections.Generic.List[object]]::new()
    # C3-A：降级明细收集（真实失败与注入失败分开保留，唯一键含 injected/scope/path/method）
    $degradedMethods = [System.Collections.Generic.List[object]]::new()
    $degradedTargets = [System.Collections.Generic.List[object]]::new()
    $best = $null
    $failedMethods = 0
    foreach ($ms in @($mSha,$mNorm,$mPara)) {
        if ($ms.state -eq 'failed') {
            $failedMethods++
            # C3 统计：仅实际失败计入；测试注入的失败不改变该统计（与 H04 语义一致）
            if (-not $ms.injected) { $stats.copyMethodFailures++ }
            # C3-A：目标级方法降级明细（注入项 injected=true，但不计入实际降级统计）
            $degradedMethods.Add([PSCustomObject][ordered]@{
                method=[string]$ms.method; scope='target'; objectPath=$Rel
                state='failed'; injected=[bool]$ms.injected; reason=[string]$ms.error
            })
        }
    }
    $evaluatedMethods = 0
    foreach ($ms in @($mSha,$mNorm,$mPara)) { if ($ms.state -eq 'ok') { $evaluatedMethods++ } }
    $degradedBaselines = 0

    # C3-B：方法级覆盖组合统计（|C| 应有组合 / |D| 完成比较）
    $requiredPairs = 0
    $completedPairs = 0
    $targetBlocking = $false
    if (($targetStatus['sha256'] -eq 'blocking') -or ($targetStatus['normHash'] -eq 'blocking') -or ($targetStatus['paragraphHashes'] -eq 'blocking')) { $targetBlocking = $true }
    $baselineBlocking = $false
    $duplicateComparison = $false
    $tripleSeen = [System.Collections.Generic.HashSet[string]]::new()

    foreach ($b in $baseline) {
        $bSha = $b.methods['sha256']; $bNorm = $b.methods['normHash']; $bPara = $b.methods['paragraphHashes']
        if ($bSha.state -eq 'failed' -or $bNorm.state -eq 'failed' -or $bPara.state -eq 'failed') { $degradedBaselines++ }

        # C3-B：基线侧确定性适用性判定；任一 blocking 即阻断，且传播至该目标
        $baselineStatus = [ordered]@{}
        $baselineStatus['sha256']  = Get-MethodStatus $bSha
        $baselineStatus['normHash'] = Get-MethodStatus $bNorm
        $baselineStatus['paragraphHashes'] = Get-MethodStatus $bPara
        foreach ($bk in @('sha256','normHash','paragraphHashes')) {
            if ($baselineStatus[$bk] -eq 'blocking') {
                $baselineBlocking = $true
                $bstate = [string]$b.methods[$bk].state
                $binj = [bool]$b.methods[$bk].injected
                # 基线侧降级明细：scope=baseline，objectPath=基线路径
                $degradedMethods.Add([PSCustomObject][ordered]@{
                    method=$bk; scope='baseline'; objectPath=$b.rel
                    state=$bstate; injected=$binj; reason=[string]$b.methods[$bk].error
                })
            }
        }

        $type = $null; $ratio = 0.0; $range = $null
        $perMethod = [ordered]@{ sha256='not-evaluated'; normHash='not-evaluated'; paragraphHashes='not-evaluated' }
        $perReason = [ordered]@{ sha256=$null; normHash=$null; paragraphHashes=$null }

        # C3-B：比较组合唯一键（target|baseline|method）——重复组合阻断完整性
        foreach ($mk in @('sha256','normHash','paragraphHashes')) {
            $key = "$Rel|$($b.rel)|$mk"
            if (-not $tripleSeen.Add($key)) { $duplicateComparison = $true }
        }

        # C3-B：组合级适用性——仅当目标侧与基线侧均 comparable 时计入 |C|，完成比较后计入 |D|；
        #   excluded-valid 的合法 not-applicable 允许排除该组合；blocking 使组合无法完成。
        # (1) SHA256 —— 失败绝不静默转为不匹配：记 failed，不写 no-match
        if ($targetStatus['sha256'] -eq 'comparable' -and $baselineStatus['sha256'] -eq 'comparable') {
            $requiredPairs++
            $perMethod['sha256'] = 'no-match'
            if ($mSha.value -eq $bSha.value) { $type='sha256-identical'; $ratio=1.0; $range='whole-file'; $perMethod['sha256']='match' }
            $completedPairs++
        } elseif ($targetStatus['sha256'] -eq 'blocking' -or $baselineStatus['sha256'] -eq 'blocking') {
            $perMethod['sha256'] = 'failed'
        } else {
            $perMethod['sha256'] = 'not-applicable'
            $perReason['sha256'] = if ($targetStatus['sha256'] -eq 'excluded-valid') { $mSha.reason } else { $bSha.reason }
        }

        # (2) normHash —— 已确认副本不被其他方法失败清除：独立评估，不被 sha 结果短路
        if ($targetStatus['normHash'] -eq 'comparable' -and $baselineStatus['normHash'] -eq 'comparable') {
            $requiredPairs++
            $perMethod['normHash'] = 'no-match'
            if ($mNorm.value -eq $bNorm.value) {
                $perMethod['normHash']='match'
                if (-not $type -or $type -eq 'paragraph-overlap' -or $type -eq 'high-similarity') { $type='normalized-identical'; $ratio=1.0; $range='whole-file(normalized)' }
            }
            $completedPairs++
        } elseif ($targetStatus['normHash'] -eq 'blocking' -or $baselineStatus['normHash'] -eq 'blocking') {
            $perMethod['normHash'] = 'failed'
        } else {
            $perMethod['normHash'] = 'not-applicable'
            $perReason['normHash'] = if ($targetStatus['normHash'] -eq 'excluded-valid') { $mNorm.reason } else { $bNorm.reason }
        }

        # (3) paragraphHashes —— 独立评估
        if ($targetStatus['paragraphHashes'] -eq 'comparable' -and $baselineStatus['paragraphHashes'] -eq 'comparable') {
            $requiredPairs++
            $inter = 0
            $bset = $bPara.value; $tset = $mPara.value
            foreach ($ph in $tset) { if ($bset.Contains($ph)) { $inter++ } }
            $ratio = [math]::Round(($inter / [double]$bset.Count),3)
            $perMethod['paragraphHashes'] = 'no-match'
            if ($inter -ge 3 -and $ratio -ge 0.6) { $perMethod['paragraphHashes']='match'; if (-not $type) { $type='high-similarity'; $range="$inter/$($bset.Count) paragraphs" } }
            elseif ($inter -ge 3 -and $ratio -ge 0.3) { $perMethod['paragraphHashes']='match'; if (-not $type) { $type='paragraph-overlap'; $range="$inter/$($bset.Count) paragraphs" } }
            $completedPairs++
        } elseif ($targetStatus['paragraphHashes'] -eq 'blocking' -or $baselineStatus['paragraphHashes'] -eq 'blocking') {
            $perMethod['paragraphHashes'] = 'failed'
        } else {
            $perMethod['paragraphHashes'] = 'not-applicable'
            $perReason['paragraphHashes'] = if ($targetStatus['paragraphHashes'] -eq 'excluded-valid') { $mPara.reason } else { $bPara.reason }
        }

        $comparisons.Add([PSCustomObject][ordered]@{ baseline=$b.rel; methods=$perMethod; methodReasons=$perReason; type=$type; ratio=$ratio; range=$range })

        # C3-A：目标级降级关系明细——该候选目标的任一方法组合出现 blocking 时记录，与目标路径/基线路径关联
        foreach ($mk in @('sha256','normHash','paragraphHashes')) {
            if ($perMethod[$mk] -eq 'failed') {
                $degradedTargets.Add([PSCustomObject][ordered]@{
                    targetPath=$Rel; baselinePath=$b.rel; method=$mk; state='failed'
                    scope= if ($targetStatus[$mk] -eq 'blocking') { 'target' } else { 'baseline' }
                    injected= if ($targetStatus[$mk] -eq 'blocking') { [bool]$methods[$mk].injected } else { [bool]$b.methods[$mk].injected }
                })
            }
        }

        if ($type) {
            $cand = [PSCustomObject]@{ source=$b.rel; type=$type; ratio=$ratio; range=$range }
            if (-not $best -or $ratio -gt $best.ratio) { $best = $cand }
        }
    }

    $strong = $best -and ($best.type -in @('sha256-identical','normalized-identical'))
    $discoveryComplete = [bool]$stats.baselineDiscoveryComplete

    # C3-B：no-match-complete 完整性（方法级覆盖率，不以 evaluatedMethods>=1 或 comparisons.length 代替）
    #   coverageComplete = 有实际可比组合(|C|>0) 且 全部组合完成有效比较(|D|==|C|) 且 无重复三元组
    $coverageComplete = ($requiredPairs -gt 0) -and ($completedPairs -eq $requiredPairs) -and (-not $duplicateComparison)
    $integrityOk = $discoveryComplete -and (-not $targetBlocking) -and (-not $baselineBlocking) -and ($failedMethods -eq 0) -and ($degradedBaselines -eq 0)

    # 四态判定（优先级：confirmed > not-evaluated > indeterminate > no-match-complete）
    # confirmed-copy 一旦成立，不被其他方法失败清除（任一可靠强匹配优先）。
    if ($strong) { $verdict='confirmed-copy'; $risk='P1'; $vreason="强匹配副本 $($best.type) 来源 $($best.source)" }
    elseif ($baseline.Count -eq 0) {
        # 无可比基线 = 未进入比较链，优先判 not-evaluated；不因方法注入失败误升级为 indeterminate
        $verdict='not-evaluated'; $risk='INFO'; $vreason='无可比公共基线，副本检测未实际评估'
    } elseif ((-not $integrityOk) -or (-not $coverageComplete)) {
        $verdict='indeterminate'; $risk='P2'
        $vreason="基线发现完整=$discoveryComplete 目标阻断=$targetBlocking 基线阻断=$baselineBlocking 方法失败=$failedMethods 基线降级=$degradedBaselines 重复比较=$duplicateComparison 覆盖=$completedPairs/$requiredPairs；无法证明完整无副本"
    } else {
        $verdict='no-match-complete'; $risk='INFO'
        $vreason="方法级覆盖 $completedPairs/$requiredPairs 基线=$($baseline.Count) 全部适用组合完成有效比较且无匹配"
    }

    # 返回对象同时暴露旧字段别名 type/source/range/ratio（既有判定链与回归测试依赖），
    # 与新字段 matchType/matchSource/matchRange/similarity 指向同一匹配结果。
    $vType = if ($best) { $best.type } else { $null }
    $vSource = if ($best) { $best.source } else { $null }
    $vRange = if ($best) { $best.range } else { $null }
    $vRatio = if ($best) { $best.ratio } else { 0.0 }
    return [PSCustomObject][ordered]@{
        verdict=$verdict; risk=$risk; reason=$vreason
        targetMethods=$targetMethods; targetStatus=$targetStatus; methods=$methods
        comparisons=@($comparisons)
        type=$vType; source=$vSource; range=$vRange; ratio=$vRatio
        matchType=$vType; matchSource=$vSource; matchRange=$vRange; similarity=$vRatio
        evaluatedMethods=$evaluatedMethods; comparableBaselines=$baseline.Count
        failedMethods=$failedMethods; degradedBaselines=$degradedBaselines
        # C3-B 覆盖率与完整性字段
        requiredPairs=$requiredPairs; completedPairs=$completedPairs; coverageComplete=$coverageComplete
        targetBlocking=$targetBlocking; baselineBlocking=$baselineBlocking; duplicateComparison=$duplicateComparison
        discoveryComplete=$discoveryComplete
        # C3-A 降级明细（含去重后的对象数组）
        degradedMethods=@($degradedMethods); degradedTargets=@($degradedTargets)
    }
}

# ---------- 单文件判定 ----------
function Judge-File {
    param([string]$Full,[string]$Rel,[int]$Depth)

    if (-not (Test-ScanBudget "文件 $Rel")) { return }
    $Rel = Normalize-RelPath $Rel
    $stats.totalFiles++
    if ($stats.totalFiles -gt $MaxFileCount) { return }

    # Git 状态（辅助证据）
    $gitSet = $null
    if ($gitMap.ContainsKey($Rel)) { $gitSet = $gitMap[$Rel] }
    if ($null -eq $gitSet) { $gitSet = [System.Collections.Generic.HashSet[string]]::new() }
    if ($gitSet.Count -eq 0 -and (Test-Path -LiteralPath $Full)) {
        [void]$gitSet.Add('untracked')
    }
    $gitDesc = if ($gitSet.Count) { ($gitSet -join '+') } else { 'unknown' }

    # 高风险路径证据：按路径段匹配，支持任意层级，匹配大小写不敏感
    $hrHit = Test-HighRiskPath $Rel

    # 设计 §5/§12（B 裁决批准）读取入口边界防御（fail-closed）：
    #   先做廉价字符串判定（".." 段），再做真实文件系统判定 Test-RealPathBoundary
    #   （GetFullPath 规范化 + 工程根边界 + reparse point）。任一不安全即跳过正文读取，
    #   登记盲区与未扫描范围，按 P2 报告待人工核验，不改变其余判定链。
    #   注意：字符串 ".." 只是快速信号，不构成边界证明；真正的越界由 Test-RealPathBoundary 判定。
    $dotdotHit = ($Rel -split '/' -contains '..')
    $boundary = Test-RealPathBoundary $Full
    if ($dotdotHit -or (-not $boundary.safe)) {
        $stats.metadataScanned++
        $kind = if ($dotdotHit -and $boundary.safe) { 'path-boundary-dotdot' } else { "path-boundary-$($boundary.kind)" }
        $b = @("路径边界不安全：$Rel", "字符串'..'命中=$dotdotHit；真实边界安全=$($boundary.safe)", "判定依据：$($boundary.reason)", '设计 §5/§12：未读取正文')
        Add-UnscannedRange $Rel "路径边界不安全，跳过正文读取：$($boundary.reason)" $kind | Out-Null
        $blindSpots.Add([PSCustomObject]@{ path=$Rel; reason="路径边界保护（$kind）：未读取正文；$($boundary.reason)" }) | Out-Null
        Add-Finding $Rel 'path-boundary-anomaly' 'P2' $b 'metadata' $gitDesc $kind '人工核验路径来源；不读取正文、不自动清理' $true $null
        return
    }

    # 设计 §4 1a（A 裁决批准）：已知 AI 私有记忆目录下的文件，仅报告路径与违规类型，不读取正文。
    # 分类契约：仅凭路径元数据（已知私有目录段）能支持的最高等级为 P1，与原 $hrHit 单证据
    # 分支 "high-risk-path" 一致；P0 原需 "路径 + 正文知识特征" 双证据，在不读正文时无法成立，
    # 不得伪造。正文是否含知识/副本证据标记为 UNKNOWN 并登记盲区，等待人工核验。
    if (Test-KnownPrivateMemoryPath $Rel) {
        $stats.metadataScanned++
        $b = @(
            "已知 AI 私有记忆目录命中：$Rel",
            '仅报告路径与类型；按设计 §4 1a 未读取文件正文',
            "高风险路径证据=$hrHit",
            '内容证据=UNKNOWN：正文未读取，无法确认是否含知识特征或公共记忆副本；不得据此升 P0'
        )
        $blindSpots.Add([PSCustomObject]@{ path=$Rel; reason='已知私有记忆目录：为保护私有正文未读取内容，内容证据 UNKNOWN' }) | Out-Null
        Add-Finding $Rel 'private-memory-path' 'P1' $b 'metadata' $gitDesc 'known-private-dir-body-not-read' '报告高度疑似（P1），等待人工核验；不读取正文、不自动清理或迁移' $true $null
        return
    }

    $ext = [System.IO.Path]::GetExtension($Full).ToLowerInvariant()
    $isRuntime = Test-AnyMatch $Rel $runtimeConfigRules
    $isBusinessDoc = ($Rel -match $businessDocRule)
    $firstClassHit = Test-FirstClassPath $Rel
    $secondRule = Test-SecondClassRule $Rel

    $classification = 'unknown'
    if ($firstClassHit) { $classification = 'public-governance' }
    elseif ($secondRule) { $classification = 'verified-project-file' }
    elseif ($isBusinessDoc) { $classification = 'business-document' }
    elseif ($isRuntime) { $classification = 'runtime-data' }
    elseif ($normalProjectExt -contains $ext) { $classification = 'known-project-asset' }

    # 第一类：精确公共治理文件；用途分类与内容扫描状态分离
    if ($firstClassHit) {
        $out = Get-ContentInfo $Full $Rel $MaxContentBytes
        Register-ContentScanState $Rel $out
        $b = @("第一类公共治理文件（精确路径），用途分类=$classification；内容扫描状态=$($out.state)")
        if ($gitSet.Contains('worktree-modified') -or $gitSet.Contains('staged')) { $b += "公共治理文件发生修改（git=$gitDesc）" }
        $incomplete = ($out.state -ne 'full' -and $out.state -ne 'restricted')
        if ($incomplete) {
            Add-Finding $Rel $classification 'P2' $b $out.state $gitDesc "classification=$classification; scan_status=$($out.state); incomplete-scan" '白名单用途已核验但内容未完整扫描，人工核验；不自动判安全' $true $null
        } else {
            Add-Finding $Rel $classification 'INFO' $b $out.state $gitDesc "classification=$classification; scan_status=$($out.state)" '记录；如为预期修改无需处置' $false $null
        }
        return
    }

    # 内容读取（统一入口）：第一/第二类与未知文件均执行，分类标签不跳过内容扫描
    $info = Get-ContentInfo $Full $Rel $MaxContentBytes
    Register-ContentScanState $Rel $info

    # 副本检测（仅全文可读时）——对所有分类一致执行，第二类不再豁免
    # C3：全文可读走结构化四态评估；否则显式 not-evaluated（不进入比较链，也不据此判安全）。
    $copy = $null
    $copyEval = $null
    if ($info.state -eq 'full' -and $info.text) {
        $copy = Test-PublicCopy $Full $info.text $Rel
        $copyEval = $copy
    } else {
        $copyEval = New-NotEvaluatedCopyEval "正文状态=$($info.state)，未进入副本比较链"
    }

    # 规则元描述统计（C1-2 / C1-4）：仅作为证据记入 basis，不再抵消知识证据、不参与风险判定。
    # 元描述命中数/metaRuleHits 只用于说明文件在描述治理规则自身，绝不改变 hasKnowledge
    # 或任何风险分支；副本 / 高风险路径 / 可疑名 / unparseable / over-size 判据一律照常生效。
    $metaRuleHits = 0
    if ($info.state -eq 'full' -and $info.text) {
        $textLower = $info.text.ToLowerInvariant()
        foreach ($mm in $metaRuleMarkers) { if ($textLower.Contains($mm.ToLowerInvariant())) { $metaRuleHits++ } }
    }

    # 组合判据
    $basis = [System.Collections.Generic.List[string]]::new()
    if ($null -ne $secondRule) { $basis.Add("第二类已核验项目文件分类：$($secondRule.use)；依据：$($secondRule.basis)（分类仅作误报辅助，不豁免任何风险检测）") }
    if ($hrHit) { $basis.Add("高风险私有记忆目录段命中：$hrHit（仅证据，结合用途）") }
    if ($info.toolContext) { $basis.Add('工具上下文/规则文件名命中（仅证据）') }
    if ($info.knowledgeHits -ge $minKnowledgeHits) { $basis.Add("内容含项目知识特征词 $($info.knowledgeHits) 处") }
    if ($metaRuleHits -gt 0) { $basis.Add("正文含规则元描述词组 $metaRuleHits 处（仅记录，不抵消知识证据、不参与风险判定）") }
    if ($copy -and $copy.type) { $basis.Add("公共记忆副本命中：$($copy.type) 来源 $($copy.source) 相似度 $($copy.ratio)") }
    $basis.Add("副本检测四态=$($copyEval.verdict)：$($copyEval.reason)")
    if ($gitSet.Count) { $basis.Add("Git 状态：$gitDesc") }

    $risk = $null; $suggestion = $null; $need = $false; $reason = $null
    $extra = $null

    $strongCopy = $copy -and ($copy.type -in @('sha256-identical','normalized-identical'))
    # C1 修正：类型化阈值在统一知识判定阶段一次性选定，下游 P0/P1/P2/INFO 全部复用 $hasKnowledge，
    # 任何分支不得重算阈值。普通文件阈值 2、业务文档阈值 4（$businessDocRule 已在 L831 先行判定 $isBusinessDoc）。
    # 元描述（$metaRuleHits）只进 basis，不参与阈值选择、不抵消知识证据、不改变风险判定。
    $knowledgeThreshold = if ($isBusinessDoc) { 4 } else { $minKnowledgeHits }
    $hasKnowledge = ($info.state -eq 'full') -and ($info.knowledgeHits -ge $knowledgeThreshold)
    $suspiciousName = $info.toolContext -or ([System.IO.Path]::GetFileName($Full) -match '(?i)(private|project|cross[-_.]?session).*memory|memory.*(store|context)|私有记忆|项目记忆|长期记忆')

    if ($hrHit -and $hasKnowledge) {
        $risk='P0'; $need=$true; $reason='high-risk-path+knowledge-content'; $suggestion='报告高风险，等待人工处置；不自动清理'
    }
    elseif ($hrHit) {
        $risk='P1'; $need=$true; $reason='high-risk-path'; $suggestion='高度疑似私有记忆，人工核验用途（路径命中仅证据）'
    }
    elseif ($info.toolContext -and $hasKnowledge -and -not $isBusinessDoc) {
        $risk='P1'; $need=$true; $reason='tool-context+knowledge-content'; $suggestion='工具上下文文件含项目知识，人工核验'
    }
    elseif ($strongCopy) {
        $risk='P1'; $need=$true; $reason="public-copy:$($copy.type)"; $suggestion='疑似公共记忆私有副本，人工核验（合法备份/导出不自动判违规）'
        $extra=[ordered]@{ matchType=$copy.type; matchSource=$copy.source; matchRange=$copy.range; similarity=$copy.ratio }
    }
    elseif ($info.state -eq 'unparseable') {
        $risk='P2'; $need=$true; $reason='unparseable-or-unreadable'; $suggestion='内容无法可靠解析或读取失败，用途未确认，不得归 INFO'
    }
    elseif ($info.state -eq 'over-size') {
        if (($binaryExt -contains $ext) -and -not $suspiciousName -and -not $hrHit) {
            # 已知二进制美术/媒体资源超限：仅记录元数据与盲区，不因体积本身判 P2。
            # 注意：这不是"判安全"——正文未扫描，盲区仍如实保留；仅避免对已知资源类型的误报。
            $risk='INFO'; $reason='known-binary-asset-over-size'; $suggestion=$infoGateSuggestion
        } else {
            $risk='P2'; $need=$true; $reason='over-size-not-classified-safe'; $suggestion='内容未完整扫描且非已核验白名单，用途未确认，不得归 INFO'
        }
    }
    elseif ($hasKnowledge) {
        # C1 修正：类型化阈值已在统一阶段选定；到达此处必然满足 knowledgeThreshold，
        # 下游不再重算阈值，也不在此分支产生 INFO（避免覆盖更高风险证据）。
        $risk='P2'; $need=$true; $reason='long-term-context-markers'; $suggestion='含高置信项目记忆特征，人工核验是否为伪装存储'
    }
    elseif ($copy -and $copy.type -eq 'high-similarity') {
        if ($isBusinessDoc) {
            $risk='INFO'; $basis.Add('docs 业务文档中高相似但未完全相同，判为正常引用（误报控制）'); $reason='business-doc-high-similarity-reference'; $suggestion=$infoGateSuggestion
        } else {
            $risk='P2'; $need=$true; $reason='high-similarity-copy'; $suggestion='高相似度副本，人工核验'
            $extra=[ordered]@{ matchType=$copy.type; matchSource=$copy.source; matchRange=$copy.range; similarity=$copy.ratio }
        }
    }
    elseif ($copy -and $copy.type -eq 'paragraph-overlap') {
        $risk='P2'; $need=$true; $reason='paragraph-overlap'; $suggestion='段落级重合，人工核验是否正常引用'
        $extra=[ordered]@{ matchType=$copy.type; matchSource=$copy.source; matchRange=$copy.range; similarity=$copy.ratio }
    }
    elseif ([string]::IsNullOrEmpty($ext)) {
        $risk='P2'; $need=$true; $reason='no-extension-unknown'; $suggestion='无扩展名文件用途不明，待人工核验（默认不判安全）'
    }
    elseif ($null -ne $secondRule -and $info.state -eq 'full' -and -not $suspiciousName) {
        # P0-1：第二类身份仅作误报分类辅助——以上所有风险判据（高风险路径/可疑名/强副本/
        # unparseable/over-size/知识特征/高相似副本）均未命中时，才据此归 INFO。
        $risk='INFO'; $reason='verified-second-class-file'; $suggestion=$infoGateSuggestion
    }
    elseif ($isBusinessDoc -and $info.state -eq 'full') {
        # C1 修正：合法 INFO 层保留 business-doc-below-knowledge-threshold reason。
        # 到达此处说明所有更高风险判据（hrHit/工具上下文/强副本/知识特征达标等）均未命中；
        # 业务文档命中普通阈值 2 但未达业务阈值 4（hasKnowledge=false）时用该 reason，
        # 否则用 verified-business-document。此 reason 仅在合法 INFO 分支使用，不覆盖更高风险证据。
        if ($info.knowledgeHits -ge $minKnowledgeHits) {
            $risk='INFO'; $reason='business-doc-below-knowledge-threshold'; $suggestion=$infoGateSuggestion
        } else {
            $risk='INFO'; $reason='verified-business-document'; $suggestion=$infoGateSuggestion
        }
    }
    elseif ($isRuntime -and $info.state -eq 'full') {
        $risk='INFO'; $reason='verified-runtime-data'; $suggestion=$infoGateSuggestion
    }
    elseif (($normalProjectExt -contains $ext) -and $info.state -eq 'full' -and -not $suspiciousName) {
        $risk='INFO'; $reason='known-project-asset-full-scan'; $suggestion=$infoGateSuggestion
    }
    elseif (($binaryExt -contains $ext) -and $info.state -eq 'restricted' -and -not $suspiciousName -and -not $hrHit) {
        # 已知二进制美术/媒体资源（PNG/PSD/FBX 等）：受限格式只做元数据扫描，保留盲区，
        # 不因"格式受限"本身判 P2。db/zip/dll 等受限格式不属于 binaryExt，仍走下方兜底 P2。
        $risk='INFO'; $reason='known-binary-asset-metadata-only'; $suggestion=$infoGateSuggestion
    }
    else {
        $risk='P2'; $need=$true; $reason='unknown-purpose-or-incomplete-scan'; $suggestion='用途不明或扫描状态不足，待人工核验（默认不判安全）'
    }

    # C3-6：indeterminate（副本检测无法完成）对应 P2——即使其他分支判为 INFO 也要提升。
    # 注意：confirmed-copy 的 P1 已由 strongCopy 分支给出，不被其他方法失败清除；此处只处理 indeterminate。
    if ($copyEval.verdict -eq 'indeterminate' -and $risk -eq 'INFO') {
        $risk='P2'; $need=$true
        $reason="copy-verdict-indeterminate; $reason"
        $suggestion='副本检测存在方法失败或基线降级，无法判定无副本；人工核验，不因未命中而判安全'
    }

    # C3：四态计数统计
    switch ($copyEval.verdict) {
        'confirmed-copy'    { $stats.copyVerdicts['confirmedCopy']++ }
        'no-match-complete' { $stats.copyVerdicts['noMatchComplete']++ }
        'indeterminate'     { $stats.copyVerdicts['indeterminate']++ }
        'not-evaluated'     { $stats.copyVerdicts['notEvaluated']++ }
    }

    # C3-A：构造统一 copyAssessment 对象（finding 级），copyEvaluation 保留为内容一致的兼容字段。
    # 保留既有字段；新增 methods.applicability/reason、comparisons.methodReasons、覆盖率与降级明细。
    $assessment = [PSCustomObject][ordered]@{
        verdict=$copyEval.verdict; risk=$copyEval.risk; reason=$copyEval.reason
        targetMethods=$copyEval.targetMethods; methods=$copyEval.methods
        comparisons=$copyEval.comparisons
        matchType=$copyEval.matchType; matchSource=$copyEval.matchSource; matchRange=$copyEval.matchRange; similarity=$copyEval.similarity
        evaluatedMethods=$copyEval.evaluatedMethods; comparableBaselines=$copyEval.comparableBaselines
        failedMethods=$copyEval.failedMethods; degradedBaselines=$copyEval.degradedBaselines
        requiredPairs=$copyEval.requiredPairs; completedPairs=$copyEval.completedPairs; coverageComplete=$copyEval.coverageComplete
        targetBlocking=$copyEval.targetBlocking; baselineBlocking=$copyEval.baselineBlocking; duplicateComparison=$copyEval.duplicateComparison
        discoveryComplete=$copyEval.discoveryComplete
    }

    # C3-A 去重：copyDegradedMethods 唯一键 (injected, scope, objectPath, method)
    $dmSeen = @{}
    $dmOut = [System.Collections.Generic.List[object]]::new()
    foreach ($d in $copyEval.degradedMethods) {
        $key = "$([bool]$d.injected)|$($d.scope)|$($d.objectPath)|$($d.method)"
        if ($dmSeen.ContainsKey($key)) {
            # 同键载荷冲突（state/reason 不同）→ 记录 scanError，不静默覆盖
            if ($dmSeen[$key].state -ne $d.state -or $dmSeen[$key].reason -ne $d.reason) {
                Add-ScanError 'degraded-dedup-conflict' $Rel "copyDegradedMethods 键冲突：$key" '同键载荷不一致，已保留首条并记录冲突' | Out-Null
            }
            continue
        }
        $dmSeen[$key] = $d
        $dmOut.Add([PSCustomObject][ordered]@{ method=$d.method; scope=$d.scope; objectPath=$d.objectPath; state=$d.state; injected=[bool]$d.injected; reason=$d.reason })
    }
    # C3-A 去重：copyDegradedTargets 唯一键 (injected, scope, targetPath, baselinePath, method)
    $dtSeen = @{}
    $dtOut = [System.Collections.Generic.List[object]]::new()
    foreach ($d in $copyEval.degradedTargets) {
        $key = "$([bool]$d.injected)|$($d.scope)|$($d.targetPath)|$($d.baselinePath)|$($d.method)"
        if ($dtSeen.ContainsKey($key)) {
            if ($dtSeen[$key].state -ne $d.state) {
                Add-ScanError 'degraded-dedup-conflict' $Rel "copyDegradedTargets 键冲突：$key" '同键载荷不一致，已保留首条并记录冲突' | Out-Null
            }
            continue
        }
        $dtSeen[$key] = $d
        $dtOut.Add([PSCustomObject][ordered]@{ targetPath=$d.targetPath; baselinePath=$d.baselinePath; method=$d.method; state=$d.state; scope=$d.scope; injected=[bool]$d.injected })
    }

    $finalExtra = [ordered]@{}
    if ($extra) { foreach ($k in $extra.Keys) { $finalExtra[$k] = $extra[$k] } }
    $finalExtra['copyAssessment'] = $assessment
    $finalExtra['copyEvaluation'] = $assessment  # 兼容字段：与 copyAssessment 内容一致（同一对象引用）
    $finalExtra['copyDegradedMethods'] = @($dmOut)   # 无降级时为 []
    $finalExtra['copyDegradedTargets'] = @($dtOut)   # 无降级时为 []

    if ($basis.Count -eq 0) { $basis.Add('未命中已知规则，用途不明') }
    $reason = "$reason; classification=$classification; scan_status=$($info.state)"
    Add-Finding $Rel $classification $risk $basis.ToArray() $info.state $gitDesc $reason $suggestion $need $finalExtra
}

# ---------- 排除目录轻量检测（受数量、深度、时间限制） ----------
$excludedLightMaxFiles = 200
$excludedLightMaxDepth = 2

function Walk-ExcludedLight {
    param([string]$Dir,[string]$RuleRel)
    $script:excludedLightCount = 0
    $queue = [System.Collections.Generic.Queue[object]]::new()
    $queue.Enqueue([PSCustomObject]@{ Path=$Dir; Depth=0 })

    while ($queue.Count -gt 0) {
        if (-not (Test-ScanBudget "排除目录轻量检测 $RuleRel")) { return }
        $node = $queue.Dequeue()
        if ($node.Depth -gt $excludedLightMaxDepth) {
            Add-UnscannedRange (Get-Rel $node.Path) "排除目录轻量检测深度超过 $excludedLightMaxDepth" 'excluded-light-depth' | Out-Null
            continue
        }
        try {
            $children = @(Get-ChildItem -LiteralPath $node.Path -Force -ErrorAction Stop)
        } catch {
            $stats.enumerationFailures++
            Add-ScanError 'directory-enumeration-failed' (Get-Rel $node.Path) $_.Exception.Message '排除目录轻量检测覆盖不完整' | Out-Null
            Set-ScanStatus 'failed' "排除目录枚举失败：$RuleRel" (Get-Rel $node.Path) 'enumeration-failed'
            continue
        }
        foreach ($child in $children) {
            if ($script:excludedLightCount -ge $excludedLightMaxFiles) {
                Set-ScanStatus 'partial' "排除目录 $RuleRel 轻量检测达到 ${excludedLightMaxFiles} 文件上限" $RuleRel 'excluded-light-count'
                return
            }
            $script:excludedLightCount++
            if (-not (Test-ScanBudget "排除目录轻量检测 $RuleRel")) { return }
            if ($child.PSIsContainer) {
                # 设计 §5/§12（B 裁决批准）：与主遍历 Walk-Dir 保持一致——排除目录内子目录入队前亦做
                # 真实路径边界校验，防止 junction / 符号链接把轻量检测引向工程外；不安全则
                # 登记未扫描范围与盲区后跳过（不跟随）。$child.FullName 由 Get-ChildItem 产生，
                # 不含 '..'，真实越界由 Test-RealPathBoundary（含父目录链校验）判定。
                $lightBoundary = Test-RealPathBoundary $child.FullName
                if (-not $lightBoundary.safe) {
                    $lightRel = Normalize-RelPath (Get-Rel $child.FullName)
                    Add-UnscannedRange $lightRel "排除目录轻量检测：子目录边界不安全，不跟随：$($lightBoundary.reason)" "enum-light-boundary-$($lightBoundary.kind)" | Out-Null
                    $blindSpots.Add([PSCustomObject]@{ path=$lightRel; reason="排除目录轻量检测边界保护（$($lightBoundary.kind)）：$($lightBoundary.reason)；未进入该子目录" }) | Out-Null
                    continue
                }
                $queue.Enqueue([PSCustomObject]@{ Path=$child.FullName; Depth=($node.Depth+1) })
            } else {
                $lrel = Normalize-RelPath (Get-Rel $child.FullName)
                $lname = $child.Name.ToLowerInvariant()
                if ($toolContextNames -contains $lname -or ($lname -match '(^|[-_.])(private[-_.]?memory|project[-_.]?memory|memory[-_.]?store|memory[-_.]?context|context[-_.]?store|私有记忆|项目记忆|长期记忆|决策日志)([-_.]|$)')) {
                    $b = @("排除目录 $RuleRel 内轻量检测命中疑似长期知识文件名：$($child.Name)",'未读取内容，保留盲区')
                    Add-Finding $lrel 'excluded-dir-candidate' 'P2' $b 'metadata' 'excluded-dir' 'excluded-dir-suspicious-name' '人工核验该文件是否为私有记忆；目录排除不等于安全' $true $null
                }
            }
        }
    }
}

# ---------- 目录遍历（深度控制 + 精确排除 + 受控轻量检测） ----------
function Walk-Dir {
    param([string]$Dir,[int]$Depth,[int]$MaxAllowedDepth = $MaxDepth)

    if (-not (Test-ScanBudget "目录 $(Get-Rel $Dir)")) { return }
    if ($Depth -gt $MaxAllowedDepth) {
        $stats.overDepthDirs++
        $relOver = Normalize-RelPath (Get-Rel $Dir)
        $overDepthList.Add($relOver)
        Add-UnscannedRange $relOver "超过扫描深度上限 $MaxAllowedDepth" 'depth-limit' | Out-Null
        return
    }

    try {
        foreach ($item in (Get-ChildItem -LiteralPath $Dir -Force -ErrorAction Stop)) {
            if (-not (Test-ScanBudget "目录 $(Get-Rel $item.FullName)")) { return }
            $rel = Normalize-RelPath (Get-Rel $item.FullName)

            # 设计 §5/§12（B 裁决批准）枚举阶段边界保护：目录项（含 junction / symlink）若指向工程根之外
            # 或为 reparse point，不跟随递归；文件项由 Judge-File 读取入口再次校验。
            # 这样可防止 junction 目录将扫描引向工程外的持久化路径。
            if ($item.PSIsContainer) {
                $dirBoundary = Test-RealPathBoundary $item.FullName
                if (-not $dirBoundary.safe) {
                    Add-UnscannedRange $rel "枚举阶段路径边界不安全，跳过该目录（不跟随）：$($dirBoundary.reason)" "enum-boundary-$($dirBoundary.kind)" | Out-Null
                    $blindSpots.Add([PSCustomObject]@{ path=$rel; reason="枚举阶段路径边界保护：$($dirBoundary.reason)；未进入该目录" }) | Out-Null
                    continue
                }
            }

            if ($item.PSIsContainer) {
                $exRule = Get-ExcludedDirRule $rel
                if ($null -ne $exRule) {
                    $stats.excludedDirs++
                    $excludedList.Add("$rel (依据：$($exRule.reason))")
                    Add-UnscannedRange $rel "按精确路径排除完整内容读取：$($exRule.reason)" 'excluded-dir' | Out-Null
                    Walk-ExcludedLight $item.FullName $rel
                    continue
                }

                $childMax = $MaxAllowedDepth
                if ((Test-HighRiskDirName $item.Name) -and $DeepScanHighRisk) {
                    $childMax = [Math]::Max($MaxAllowedDepth, ($MaxDepth + 2))
                }
                if (($Depth + 1) -gt $childMax) {
                    $stats.overDepthDirs++
                    $overDepthList.Add($rel)
                    Add-UnscannedRange $rel "超过扫描深度上限 $childMax" 'depth-limit' | Out-Null
                    continue
                }
                Walk-Dir $item.FullName ($Depth+1) $childMax
            } else {
                Judge-File $item.FullName $rel $Depth
            }
        }
    } catch {
        $stats.enumerationFailures++
        Add-ScanError 'directory-enumeration-failed' (Get-Rel $Dir) $_.Exception.Message '该目录未被枚举，覆盖不完整' | Out-Null
        Set-ScanStatus 'failed' "目录枚举失败：$(Get-Rel $Dir)" (Get-Rel $Dir) 'enumeration-failed'
    }
}

Walk-Dir $repoRoot 0 $MaxDepth

# C3-7：任一"实际"副本检测降级必须传播至全局 scanStatus=partial。
# 测试钩子注入的失败不计入 actualCopyDegraded，保持既有 H04 语义（注入不改变整体扫描状态）。
if ($script:actualCopyDegraded -and $stats.scanStatus -ne 'failed') {
    Set-ScanStatus 'partial' '实际副本检测降级：存在方法失败或基线指纹缺失，副本检测覆盖不完整' $null $null
}

$sw.Stop()
Restore-GitOptionalLocks
$stats.gitOptionalLocksRestored = Test-GitOptionalLocksRestored
# 注意：控制台编码不在此时恢复，必须等到下方 JSON/文本全部输出到 stdout 之后，
# 由 finally 中的 Restore-ConsoleEncoding 恢复，否则中文输出会按系统 ANSI 编码乱码。
# 设计 §12/§14（C 裁决批准）：恢复只读模式退出码恒为 0 的既有设计约定。
# 风险发现、扫描不完整与扫描错误一律通过既有报告字段表达（findings / p0-p1-p2 /
# scanStatus / scanStatusReason / scanErrors / blindSpots / unscannedRanges），不伪装为扫描成功。
$script:exitCode = 0

$summaryLine = "SUMMARY: scan=$($stats.scanStatus) P0=$($stats.p0) P1=$($stats.p1) P2=$($stats.p2) INFO=$($stats.info) | files=$($stats.totalFiles) full=$($stats.fullyScanned) meta=$($stats.metadataScanned) notscanned=$($stats.notScanned) unparseable=$($stats.unparseable) oversize=$($stats.overSizeLimit) overDepthDirs=$($stats.overDepthDirs) excludedDirs=$($stats.excludedDirs) errors=$($stats.scanErrors) degraded=$($stats.copyDetectionDegraded) methodFailures=$($stats.copyMethodFailures) verdicts[confirmed=$($stats.copyVerdicts['confirmedCopy']) nomatch=$($stats.copyVerdicts['noMatchComplete']) indet=$($stats.copyVerdicts['indeterminate']) notEval=$($stats.copyVerdicts['notEvaluated'])] unscannedRanges=$($stats.unscannedRanges) | elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,2))s"

if ($Json) {
    $result = [ordered]@{
        stats = $stats
        summary = $summaryLine
        branch = $stats.branch
        scanComplete = $stats.scanComplete
        scanStatus = $stats.scanStatus
        scanStatusReason = $stats.scanStatusReason
        findings = @($findings)
        overDepthPaths = @($overDepthList)
        excludedPaths = @($excludedList)
        unscannedRanges = @($unscannedRanges)
        scanErrors = @($scanErrors)
        blindSpots = @($blindSpots)
        capabilityNote = '只读扫描器：只发现与报告，不阻止本地文件创建；未来 C/D 阻断模式须独立设计退出码。'
    }
    $result | ConvertTo-Json -Depth 12
} else {
    Write-Output "=== 阶段B公共记忆只读扫描器 $RuleVersion ==="
    Write-Output "repo: $repoRoot"
    Write-Output "branch: $($stats.branch)"
    Write-Output "ruleVersion: $RuleVersion"
    Write-Output "parameters: maxContentBytes=$MaxContentBytes maxDepth=$MaxDepth maxFileCount=$MaxFileCount maxExecutionTimeSec=$MaxExecutionTimeSec deepScanHighRisk=$([bool]$DeepScanHighRisk)"
    Write-Output ""
    Write-Output $summaryLine
    Write-Output "scanStatus: $($stats.scanStatus) | reason: $($stats.scanStatusReason)"
    Write-Output ""
    foreach ($f in $findings) {
        if ($f.riskLevel -eq 'INFO') { continue }
        Write-Output ("[$($f.riskLevel)] {0} | class={1} scan={2} git={3} review={4}" -f $f.path,$f.classification,$f.scanStatus,$f.gitState,$f.needsManualReview)
        foreach ($b in $f.basis) { Write-Output "    - $b" }
        Write-Output "    -> $($f.suggestion)"
    }
    if ($overDepthList.Count) { Write-Output ""; Write-Output "超深度未扫描目录($($overDepthList.Count)):"; $overDepthList | ForEach-Object { Write-Output "    $_" } }
    if ($scanErrors.Count) { Write-Output ""; Write-Output "扫描异常($($scanErrors.Count)):"; $scanErrors | ForEach-Object { Write-Output "    [$($_.category)] $($_.target): $($_.message)" } }
    if ($unscannedRanges.Count) { Write-Output ""; Write-Output "未扫描范围($($unscannedRanges.Count)):"; $unscannedRanges | ForEach-Object { Write-Output "    [$($_.kind)] $($_.target): $($_.reason)" } }
    if ($blindSpots.Count) { Write-Output ""; Write-Output "扫描盲区($($blindSpots.Count)):"; $blindSpots | ForEach-Object { Write-Output "    $($_.path): $($_.reason)" } }
    Write-Output ""
    Write-Output "注：扫描器只发现与报告，不修改任何被扫描文件；退出码恒为 0（只读模式）。"
}

} finally {
    Restore-GitOptionalLocks
    Restore-ConsoleEncoding
}

exit $script:exitCode

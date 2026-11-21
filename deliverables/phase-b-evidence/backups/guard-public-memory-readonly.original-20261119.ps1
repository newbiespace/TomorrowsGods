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
# 退出码：只读模式恒为 0（含发现 P0/P1/P2）；脚本自身技术错误输出明确信息。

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
$RuleVersion = 'guard-public-memory-readonly/1.1-fix'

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

function Get-Sha256 {
    param([string]$Full)
    try { return (Get-FileHash -LiteralPath $Full -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant() }
    catch {
        Add-ScanError 'hash-failed' $Full $_.Exception.Message 'SHA256 指纹缺失，副本检测能力下降' | Out-Null
        return $null
    }
}

function Get-NormHash {
    param([string]$Text,[string]$Rel = '')
    try {
        # 测试钩子：仅当显式设置 GUARD_TEST_INJECT_HASH_FAIL=both/norm 时模拟异常，
        # 用于验证降级被结构化记录；正常扫描该变量不存在，行为完全不变。
        if ($env:GUARD_TEST_INJECT_HASH_FAIL -in @('both','norm')) { throw 'injected normalization failure (test)' }
        $n = $Text -replace "`r`n","`n" -replace "[ \t]+"," " -replace "\s*\n\s*","`n"
        $n = $n.Trim().ToLowerInvariant()
        if ([string]::IsNullOrEmpty($n)) { return $null }
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($n)
        $sha = [System.Security.Cryptography.SHA256]::Create()
        try { return ([System.BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-','').ToLowerInvariant() } finally { $sha.Dispose() }
    } catch {
        # P1：不再静默降级——结构化记录副本检测能力下降，且不据此判定文件安全
        Add-ScanError 'copy-detection-degraded' $Rel "规范化哈希计算异常：$($_.Exception.Message)" '公共副本检测能力下降（规范化指纹不可用）；不得据此判定文件安全' | Out-Null
        $stats.copyDetectionDegraded++
        return $null
    }
}

function Get-ParaHashes {
    param([string]$Text,[string]$Rel = '')
    $set = [System.Collections.Generic.HashSet[string]]::new()
    try {
        if ($env:GUARD_TEST_INJECT_HASH_FAIL -in @('both','para')) { throw 'injected paragraph-hash failure (test)' }
        $paras = $Text -split "`r?`n`r?`n|`n`n"
        foreach ($p in $paras) {
            $pn = ($p -replace "[ \t`r`n]+"," ").Trim().ToLowerInvariant()
            if ($pn.Length -lt 40) { continue }
            $bytes = [System.Text.Encoding]::UTF8.GetBytes($pn)
            $sha = [System.Security.Cryptography.SHA256]::Create()
            try { [void]$set.Add(([System.BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-','').ToLowerInvariant()) } finally { $sha.Dispose() }
        }
    } catch {
        Add-ScanError 'copy-detection-degraded' $Rel "段落哈希计算异常：$($_.Exception.Message)" '公共副本检测能力下降（段落指纹不完整）；不得据此判定文件安全' | Out-Null
        $stats.copyDetectionDegraded++
    }
    return $set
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

# ---------- 公共记忆基线（第一类 + memory/ 下文本） ----------
$baseline = [System.Collections.Generic.List[object]]::new()
foreach ($rel in $firstClass) {
    # 标准配置模板（gitignore/gitattributes/editorconfig）跨项目通用、非项目私有知识，
    # 不作为公共副本比对基线，避免正常配置文件互相段落重合被误判为记忆副本。
    # 注意：这只是不作为"副本基线来源"，这些文件本身仍照常扫描，知识特征等判据不受影响。
    $baseName = ([System.IO.Path]::GetFileName($rel)).ToLowerInvariant()
    if ($baseName -in @('.gitignore','.gitattributes','.editorconfig')) { continue }
    $full = Join-Path $repoRoot ($rel -replace '/',[System.IO.Path]::DirectorySeparatorChar)
    if (Test-Path -LiteralPath $full -PathType Leaf) {
        $h = Get-Sha256 $full
        $decoded = Read-ScanText $full
        if ($decoded.ok -and $decoded.text) {
            $baseline.Add([PSCustomObject]@{ rel=$rel; sha=$h; norm=(Get-NormHash $decoded.text $rel); paras=(Get-ParaHashes $decoded.text $rel) })
        } else {
            Add-ScanError 'baseline-decode-failed' $rel $decoded.error '公共副本基线缺少该文件；副本检测覆盖率下降' | Out-Null
        }
    }
}
# memory/ 下公共日志也纳入基线
$memDir = Join-Path $repoRoot 'memory'
if (Test-Path -LiteralPath $memDir -PathType Container) {
    foreach ($mf in Get-ChildItem -LiteralPath $memDir -File -Filter '*.md' -ErrorAction SilentlyContinue) {
        $rel = Get-Rel $mf.FullName
        if ($firstClass -contains $rel) { continue }
        $decoded = Read-ScanText $mf.FullName
        if ($decoded.ok -and $decoded.text) {
            $baseline.Add([PSCustomObject]@{ rel=$rel; sha=(Get-Sha256 $mf.FullName); norm=(Get-NormHash $decoded.text $rel); paras=(Get-ParaHashes $decoded.text $rel) })
        } else {
            Add-ScanError 'baseline-decode-failed' $rel $decoded.error '公共副本基线缺少该日志；副本检测覆盖率下降' | Out-Null
        }
    }
}

# ---------- 副本检测 ----------
function Test-PublicCopy {
    param([string]$Full,[string]$Text,[string]$Rel = '')
    $sha = Get-Sha256 $Full
    $norm = Get-NormHash $Text $Rel
    $paras = Get-ParaHashes $Text $Rel
    $best = $null
    foreach ($b in $baseline) {
        $type = $null; $ratio = 0.0; $range = $null
        if ($sha -and $b.sha -and $sha -eq $b.sha) { $type='sha256-identical'; $ratio=1.0; $range='whole-file' }
        elseif ($norm -and $b.norm -and $norm -eq $b.norm) { $type='normalized-identical'; $ratio=1.0; $range='whole-file(normalized)' }
        else {
            $inter = 0
            if ($null -ne $paras -and $null -ne $b.paras) {
                foreach ($ph in $paras) { if ($b.paras.Contains($ph)) { $inter++ } }
            }
            if ($null -ne $b.paras -and $b.paras.Count -gt 0) {
                $ratio = [math]::Round(($inter / [double]$b.paras.Count),3)
                if ($inter -ge 3 -and $ratio -ge 0.6) { $type='high-similarity'; $range="$inter/$($b.paras.Count) paragraphs" }
                elseif ($inter -ge 3 -and $ratio -ge 0.3) { $type='paragraph-overlap'; $range="$inter/$($b.paras.Count) paragraphs" }
            }
        }
        if ($type) {
            $cand = [PSCustomObject]@{ source=$b.rel; type=$type; ratio=$ratio; range=$range }
            if (-not $best -or $ratio -gt $best.ratio) { $best = $cand }
        }
    }
    return $best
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
    $copy = $null
    if ($info.state -eq 'full' -and $info.text) { $copy = Test-PublicCopy $Full $info.text $Rel }

    # 组合判据
    $basis = [System.Collections.Generic.List[string]]::new()
    if ($null -ne $secondRule) { $basis.Add("第二类已核验项目文件分类：$($secondRule.use)；依据：$($secondRule.basis)（分类仅作误报辅助，不豁免任何风险检测）") }
    if ($hrHit) { $basis.Add("高风险私有记忆目录段命中：$hrHit（仅证据，结合用途）") }
    if ($info.toolContext) { $basis.Add('工具上下文/规则文件名命中（仅证据）') }
    if ($info.knowledgeHits -ge $minKnowledgeHits) { $basis.Add("内容含项目知识特征词 $($info.knowledgeHits) 处") }
    if ($copy) { $basis.Add("公共记忆副本命中：$($copy.type) 来源 $($copy.source) 相似度 $($copy.ratio)") }
    if ($gitSet.Count) { $basis.Add("Git 状态：$gitDesc") }

    $risk = $null; $suggestion = $null; $need = $false; $reason = $null
    $extra = $null

    $strongCopy = $copy -and ($copy.type -in @('sha256-identical','normalized-identical'))
    # 规则元描述识别：正文命中多个"检测规则定义"词组时，说明该文件在实现/描述治理规则本身，
    # 其中的知识特征词是规则定义用语而非存储的私有记忆。此判断只影响 knowledge 证据是否成立，
    # 不豁免副本 / 高风险路径 / 可疑文件名 / unparseable / over-size 等任何风险判据。
    $metaRuleHits = 0
    if ($info.state -eq 'full' -and $info.text) {
        $textLower = $info.text.ToLowerInvariant()
        foreach ($mm in $metaRuleMarkers) { if ($textLower.Contains($mm.ToLowerInvariant())) { $metaRuleHits++ } }
    }
    $isRuleDefText = ($metaRuleHits -ge 3)
    $hasKnowledge = ($info.state -eq 'full') -and ($info.knowledgeHits -ge $minKnowledgeHits) -and (-not $isRuleDefText)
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
            $risk='INFO'; $reason='known-binary-asset-over-size'; $suggestion='已知二进制美术资源超限：保留盲区，不因体积判风险（正文未扫描，不作为安全结论）'
        } else {
            $risk='P2'; $need=$true; $reason='over-size-not-classified-safe'; $suggestion='内容未完整扫描且非已核验白名单，用途未确认，不得归 INFO'
        }
    }
    elseif ($hasKnowledge) {
        $kb = if ($isBusinessDoc) { 4 } else { $minKnowledgeHits }
        if ($info.knowledgeHits -ge $kb) {
            $risk='P2'; $need=$true; $reason='long-term-context-markers'; $suggestion='含高置信项目记忆特征，人工核验是否为伪装存储'
        } else {
            $risk='INFO'; $reason='business-doc-below-knowledge-threshold'; $suggestion='业务文档特征词低于阈值，记录不清理'
        }
    }
    elseif ($copy -and $copy.type -eq 'high-similarity') {
        if ($isBusinessDoc) {
            $risk='INFO'; $basis.Add('docs 业务文档中高相似但未完全相同，判为正常引用（误报控制）'); $reason='business-doc-high-similarity-reference'; $suggestion='记录为业务引用，不作违规'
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
        $risk='INFO'; $reason='verified-second-class-file'; $suggestion='第二类已核验项目文件，全部风险检测已执行且未命中，记录不清理'
    }
    elseif ($isBusinessDoc -and $info.state -eq 'full') {
        $risk='INFO'; $reason='verified-business-document'; $suggestion='已核验业务文档，记录不清理'
    }
    elseif ($isRuntime -and $info.state -eq 'full') {
        $risk='INFO'; $reason='verified-runtime-data'; $suggestion='已核验运行配置/日志/缓存，记录不清理'
    }
    elseif (($normalProjectExt -contains $ext) -and $info.state -eq 'full' -and -not $suspiciousName) {
        $risk='INFO'; $reason='known-project-asset-full-scan'; $suggestion='已核验项目资产/代码文件，记录不清理'
    }
    elseif (($binaryExt -contains $ext) -and $info.state -eq 'restricted' -and -not $suspiciousName -and -not $hrHit) {
        # 已知二进制美术/媒体资源（PNG/PSD/FBX 等）：受限格式只做元数据扫描，保留盲区，
        # 不因"格式受限"本身判 P2。db/zip/dll 等受限格式不属于 binaryExt，仍走下方兜底 P2。
        $risk='INFO'; $reason='known-binary-asset-metadata-only'; $suggestion='已知二进制美术资源，仅元数据扫描并保留盲区，不因格式判风险'
    }
    else {
        $risk='P2'; $need=$true; $reason='unknown-purpose-or-incomplete-scan'; $suggestion='用途不明或扫描状态不足，待人工核验（默认不判安全）'
    }

    if ($basis.Count -eq 0) { $basis.Add('未命中已知规则，用途不明') }
    $reason = "$reason; classification=$classification; scan_status=$($info.state)"
    Add-Finding $Rel $classification $risk $basis.ToArray() $info.state $gitDesc $reason $suggestion $need $extra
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

$sw.Stop()
Restore-GitOptionalLocks
$stats.gitOptionalLocksRestored = Test-GitOptionalLocksRestored
# 注意：控制台编码不在此时恢复，必须等到下方 JSON/文本全部输出到 stdout 之后，
# 由 finally 中的 Restore-ConsoleEncoding 恢复，否则中文输出会按系统 ANSI 编码乱码。
$violations = $stats.p0 + $stats.p1 + $stats.p2
$summaryLine = "SUMMARY: scan=$($stats.scanStatus) P0=$($stats.p0) P1=$($stats.p1) P2=$($stats.p2) INFO=$($stats.info) | files=$($stats.totalFiles) full=$($stats.fullyScanned) meta=$($stats.metadataScanned) notscanned=$($stats.notScanned) unparseable=$($stats.unparseable) oversize=$($stats.overSizeLimit) overDepthDirs=$($stats.overDepthDirs) excludedDirs=$($stats.excludedDirs) errors=$($stats.scanErrors) degraded=$($stats.copyDetectionDegraded) unscannedRanges=$($stats.unscannedRanges) | elapsed=$([math]::Round($sw.Elapsed.TotalSeconds,2))s"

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
    Write-Output "=== 阶段B公共记忆只读扫描器 v1.1-fix ==="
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

exit 0

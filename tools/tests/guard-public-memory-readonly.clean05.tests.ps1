#Requires -Version 5.1
# TG-WB-GIT-CLEAN-05: guard-public-memory-readonly.ps1 真实回归
# 夹具只建在仓库内受控临时目录 tools/.tmp/ 下（已被 .gitignore 忽略），
# 不再使用系统 Temp；不触碰真实工作区，不进入 Play Mode。
# 变更依据：TG-MAINT-03 项目外写入硬门禁（AGENTS.md §9）。
[CmdletBinding()]
param(
    [string]$RepoRoot,
    [string]$ExpectedRuleVersion = 'guard-public-memory-readonly/1.2-c1c3',
    [string]$BaseCommit = 'e38c9761e5aba363daf4c2c1187ea102f6332591',
    [switch]$KeepFixtures
)

$ErrorActionPreference = 'Stop'
if (-not $RepoRoot) {
    $scriptPath = $MyInvocation.MyCommand.Path
    if (-not $scriptPath) { $scriptPath = $PSScriptRoot }
    $RepoRoot = Split-Path (Split-Path (Split-Path $scriptPath -Parent) -Parent) -Parent
}
$scanner = Join-Path $RepoRoot 'tools/guard-public-memory-readonly.ps1'
$designDoc = Join-Path $RepoRoot 'docs/60-执行/17-阶段B公共记忆只读扫描器设计.md'
# 夹具根目录：仓库内受控临时目录（tools/.tmp/），禁止落到系统 Temp。
# 保留"隔离 + 随机 guid + 结束后只删自己创建的对象"的原有安全设计。
$fixtureBase = Join-Path $RepoRoot 'tools/.tmp'
if (-not (Test-Path -LiteralPath $fixtureBase)) {
    New-Item -ItemType Directory -Path $fixtureBase -Force | Out-Null
}
$root = Join-Path $fixtureBase ('tg-clean05-' + [guid]::NewGuid().ToString('N'))
$sentinel = 'CLEAN05_SENTINEL_' + [guid]::NewGuid().ToString('N')
New-Item -ItemType Directory -Path $root -Force | Out-Null

# 夹具位于仓库内，外层仓库会让"无关目录"也查到 git 信息。用 git 天花板目录把
# 向上查找限制在夹具根之内，保持"无 git 信息的无关目录"这一原始测试语义。
# 子进程继承本进程环境，故直接设置进程级变量，结束时恢复原值。
$prevCeiling = $env:GIT_CEILING_DIRECTORIES
$env:GIT_CEILING_DIRECTORIES = $root

$script:results = [System.Collections.Generic.List[object]]::new()
function Add-Result {
    param([string]$Id, [string]$Group, [bool]$Passed, [string]$Detail)
    $script:results.Add([PSCustomObject][ordered]@{ id=$Id; group=$Group; passed=$Passed; detail=$Detail })
}
function Assert-True {
    param([string]$Id, [string]$Group, [bool]$Condition, [string]$Detail)
    Add-Result $Id $Group ([bool]$Condition) $Detail
}
function Write-FixtureFile {
    param([string]$Path, [string]$Text)
    $dir = Split-Path $Path -Parent
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    $normalized = ($Text -replace "`r`n", "`n") -replace "`n", "`r`n"
    [System.IO.File]::WriteAllText($Path, $normalized, (New-Object System.Text.UTF8Encoding($false)))
}
function New-BaselineFixture {
    param([string]$Name, [switch]$OmitLicense, [switch]$NoGit)
    $dir = Join-Path $root $Name
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    if (-not $NoGit) { & git -C $dir init -q 2>$null | Out-Null }
    Write-FixtureFile (Join-Path $dir 'AGENTS.md') "# AGENTS`r`nProject fixture for scanner regression."
    Write-FixtureFile (Join-Path $dir 'README.md') "# Fixture"
    Write-FixtureFile (Join-Path $dir 'BACKLOG.md') "# Backlog`r`nNo task."
    Write-FixtureFile (Join-Path $dir 'CHANGELOG.md') "# Changelog`r`nUnreleased."
    if (-not $OmitLicense) { Write-FixtureFile (Join-Path $dir 'LICENSE') "MIT" }
    Write-FixtureFile (Join-Path $dir 'memory/MEMORY.md') "# Public memory`r`nFixture baseline only."
    return $dir
}
function Get-TreeSnapshot {
    param([string]$Dir)
    $map = @{}
    foreach ($f in (Get-ChildItem -LiteralPath $Dir -Recurse -Force -File -ErrorAction SilentlyContinue)) {
        $rel = $f.FullName.Substring($Dir.Length).TrimStart([char]'\', [char]'/')
        try { $map[$rel] = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash } catch { $map[$rel] = 'READ_FAILED' }
    }
    return $map
}
function Compare-Snapshot {
    param($Before, $After)
    $diff = @()
    foreach ($k in @($Before.Keys + $After.Keys | Select-Object -Unique)) {
        if (-not $Before.ContainsKey($k) -or -not $After.ContainsKey($k) -or $Before[$k] -ne $After[$k]) { $diff += $k }
    }
    return $diff
}
function Invoke-Scanner {
    param([string]$ScriptPath, [string]$Fixture, [string[]]$Extra = @(), [switch]$TextMode)
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'powershell.exe'
    $jsonArg = if ($TextMode) { '' } else { ' -Json' }
    $psi.Arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $ScriptPath + '" -Path "' + $Fixture + '"' + $jsonArg + ' ' + ($Extra -join ' ')
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $psi.StandardErrorEncoding = New-Object System.Text.UTF8Encoding($false)
    $p = New-Object System.Diagnostics.Process
    $p.StartInfo = $psi
    $p.Start() | Out-Null
    $out = $p.StandardOutput.ReadToEnd()
    $err = $p.StandardError.ReadToEnd()
    $p.WaitForExit()
    $json = $null
    if ($out.Trim()) { try { $json = $out | ConvertFrom-Json } catch { $json = $null } }
    return [PSCustomObject]@{ ExitCode=$p.ExitCode; StdOut=$out; StdErr=$err; Json=$json }
}
function Find-Finding {
    param($Json, [string]$Path)
    if ($null -eq $Json -or $null -eq $Json.findings) { return $null }
    return @($Json.findings | Where-Object { $_.path -eq $Path } | Select-Object -First 1)
}
function BasisText {
    param($Finding)
    if ($null -eq $Finding -or $null -eq $Finding.basis) { return '' }
    return (@($Finding.basis) -join ' | ')
}

try {
    # --- A: 已知私有记忆路径只按路径元数据报 P1，不读正文 ---
    $a = New-BaselineFixture 'A-path-level'
    Write-FixtureFile (Join-Path $a '.workbuddy/memory/2026-11-20.md') ("# Private`r`n$sentinel-A1`r`n项目决策：不得读取正文")
    Write-FixtureFile (Join-Path $a '.codex/context.md') ("# Codex context`r`n$sentinel-A2")
    Write-FixtureFile (Join-Path $a 'docs/60-执行/19-合法设计文档.md') ("# Design`r`n项目长期记忆只是本文档讨论的主题，不是本文用途；公共记忆唯一化属于治理说明。")
    $outside = Join-Path $root 'outside'
    New-Item -ItemType Directory -Path $outside -Force | Out-Null
    Write-FixtureFile (Join-Path $outside 'linked-secret.md') ("$sentinel-B1`r`n项目决策：仓库外文件")
    New-Item -ItemType Junction -Path (Join-Path $a 'linked-outside') -Target $outside -Force | Out-Null
    Write-FixtureFile (Join-Path $a 'unity-project/Library/private_memory.md') ("$sentinel-E3`r`n跨会话复用 私有记忆")
    Write-FixtureFile (Join-Path $a 'notes/normal.md') 'Normal note. A harmless sentence.'
    $aBefore = Get-TreeSnapshot $a
    $aRun = Invoke-Scanner $scanner $a
    $aAfter = Get-TreeSnapshot $a

    $fA1 = Find-Finding $aRun.Json '.workbuddy/memory/2026-11-20.md'
    $okA1 = ($null -ne $fA1) -and ($fA1.classification -eq 'private-memory-path') -and ($fA1.riskLevel -eq 'P1') -and
            ($fA1.scanStatus -eq 'metadata') -and ((BasisText $fA1) -match '内容证据=UNKNOWN') -and
            (-not ($aRun.StdOut.Contains("$sentinel-A1")))
    Assert-True 'A-01' 'A' $okA1 'A1: .workbuddy 私有路径报 P1/private-memory-path，正文哨兵未出现在输出'

    $fA2 = Find-Finding $aRun.Json '.codex/context.md'
    $okA2 = ($null -ne $fA2) -and ($fA2.classification -eq 'private-memory-path') -and ($fA2.riskLevel -eq 'P1') -and
            (-not ($aRun.StdOut.Contains("$sentinel-A2")))
    Assert-True 'A-02' 'A' $okA2 'A2: .codex 工具目录变体同样仅路径级 P1，正文哨兵未出现'

    $fA3 = Find-Finding $aRun.Json 'docs/60-执行/19-合法设计文档.md'
    $okA3 = ($null -ne $fA3) -and ($fA3.classification -ne 'private-memory-path') -and
            (@($aRun.Json.findings | Where-Object { $_.path -eq 'docs/60-执行/19-合法设计文档.md' -and $_.riskLevel -eq 'P0' }).Count -eq 0)
    Assert-True 'A-03' 'A' $okA3 'A3: 合法业务文档含治理词语不误判为 private-memory-path/P0'

    # --- B: 路径边界 fail-closed（junction 不跟随）与分类契约 ---
    $bRanges = @($aRun.Json.unscannedRanges | Where-Object { $_.kind -like 'enum-boundary-*' -and $_.target -eq 'linked-outside' })
    $bBlind = @($aRun.Json.blindSpots | Where-Object { $_.path -eq 'linked-outside' })
    $outsideFindings = @($aRun.Json.findings | Where-Object { $_.path -like '*linked-secret.md*' })
    $okB1 = ($bRanges.Count -ge 1) -and ($bBlind.Count -ge 1) -and ($outsideFindings.Count -eq 0) -and (-not ($aRun.StdOut.Contains("$sentinel-B1")))
    Assert-True 'B-01' 'B' $okB1 'B1: 仓库外 junction 不跟随，登记 enum-boundary-* 与盲区，外部正文哨兵未出现'

    $scriptText = [System.IO.File]::ReadAllText($scanner)
    $designText = [System.IO.File]::ReadAllText($designDoc)
    $okB2 = ($scriptText -match "'path-boundary-anomaly'\s*'\s*P2\s*'") -and ($scriptText -match 'path-boundary-dotdot') -and ($designText -match 'path-boundary-anomaly')
    Assert-True 'B-02' 'B' $okB2 'B2: path-boundary-anomaly(P2) 与 path-boundary-dotdot 契约在脚本/设计中一致（文件符号链接需管理员权限，本环境以契约一致性核验）'

    $bFalse = @($aRun.Json.findings | Where-Object { $_.classification -eq 'path-boundary-anomaly' -and $_.path -eq 'notes/normal.md' })
    $okB3 = ($bFalse.Count -eq 0)
    Assert-True 'B-03' 'B' $okB3 'B3: 正常嵌套目录不产生路径边界误报'

    # --- C: 基线边界 fail-closed ---
    $c = New-BaselineFixture 'C-memory-junction'
    $outsideMem = Join-Path $root 'outside-memory'
    New-Item -ItemType Directory -Path $outsideMem -Force | Out-Null
    Write-FixtureFile (Join-Path $outsideMem 'MEMORY.md') ("$sentinel-C1`r`n项目决策：外部基线")
    Write-FixtureFile (Join-Path $outsideMem '2026-11-22.md') ("$sentinel-C1b`r`n跨会话复用")
    Remove-Item -LiteralPath (Join-Path $c 'memory') -Recurse -Force
    New-Item -ItemType Junction -Path (Join-Path $c 'memory') -Target $outsideMem -Force | Out-Null
    Write-FixtureFile (Join-Path $c 'candidate.md') 'An ordinary candidate file.'
    $cBefore = Get-TreeSnapshot $c
    $cRun = Invoke-Scanner $scanner $c
    $cErr = @($cRun.Json.scanErrors | Where-Object { $_.category -eq 'baseline-boundary-unsafe' })
    $cRange = @($cRun.Json.unscannedRanges | Where-Object { $_.kind -like 'baseline-boundary-unsafe-*' })
    $okC1 = ($cErr.Count -ge 1) -and ($cRange.Count -ge 1) -and
            ($cRun.Json.stats.baselineDiscoveryComplete -eq $false) -and
            ($cRun.Json.stats.copyVerdicts.noMatchComplete -eq 0) -and
            ($cRun.Json.scanStatus -eq 'partial') -and ($cRun.ExitCode -eq 0) -and
            (-not ($cRun.StdOut.Contains("$sentinel-C1"))) -and (-not ($cRun.StdOut.Contains("$sentinel-C1b")))
    Assert-True 'C-01' 'C' $okC1 'C1: memory junction 基线边界不安全→禁止 no-match-complete，scanStatus=partial，退出码 0，外部正文未读'

    $d2 = New-BaselineFixture 'C-missing-baseline' -OmitLicense
    Write-FixtureFile (Join-Path $d2 'candidate.md') 'Another ordinary candidate.'
    $c2Run = Invoke-Scanner $scanner $d2
    $miss = @($c2Run.Json.scanErrors | Where-Object { $_.category -eq 'baseline-missing' })
    $okC2 = ($miss.Count -ge 1) -and ($c2Run.Json.stats.baselineRequiredMissing -ge 1) -and
            ($c2Run.Json.stats.baselineDiscoveryComplete -eq $false) -and ($c2Run.Json.stats.copyVerdicts.noMatchComplete -eq 0) -and ($c2Run.ExitCode -eq 0)
    Assert-True 'C-02' 'C' $okC2 'C2: 必需基线缺失→基线发现不完整，禁止 no-match-complete'

    $n = New-BaselineFixture 'C-normal'
    Write-FixtureFile (Join-Path $n 'notes/normal.md') 'Normal note. Nothing private here.'
    $nRun = Invoke-Scanner $scanner $n
    $nErr = @($nRun.Json.scanErrors | Where-Object { $_.category -in @('baseline-boundary-unsafe','baseline-missing') })
    $okC3 = ($nErr.Count -eq 0) -and ($nRun.Json.stats.baselineDiscoveryComplete -eq $true) -and
            ($nRun.Json.stats.copyVerdicts.noMatchComplete -ge 1) -and ($nRun.Json.scanStatus -ne 'partial')
    Assert-True 'C-03' 'C' $okC3 'C3: 正常夹具基线完整，无 fail-closed 误触发，完整无副本判定可用'

    # --- D: RuleVersion 语义一致性 ---
    $versionOk = ($aRun.Json.stats.ruleVersion -eq $ExpectedRuleVersion) -and
                 ($scriptText -match [regex]::Escape("`$RuleVersion = '$ExpectedRuleVersion'")) -and
                 ($scriptText -notmatch '1\.1-fix') -and
                 ($designText -match 'VERIFIED_LOCAL_2026-11-28') -and
                 ($designText -notmatch '实施状态：`IMPLEMENTED_UNVERIFIED`') -and
                 ($designText -notmatch '当前实际运行版本仍为') -and
                 ([regex]::Matches($scriptText, [regex]::Escape('$RuleVersion = ')).Count -eq 1)
    Assert-True 'D-01' 'D' $versionOk 'D1: JSON/脚本常量/设计登记均为 1.2-c1c3；文档已收口为 VERIFIED_LOCAL_2026-11-28，1.1-fix 仅保留为历史裁定记录'

    $textRun = Invoke-Scanner $scanner $n -TextMode
    $textOk = ($textRun.ExitCode -eq 0) -and ($textRun.StdOut -match [regex]::Escape($ExpectedRuleVersion)) -and
              ($textRun.StdOut -match 'SUMMARY: scan=') -and ($textRun.StdOut -match '退出码恒为 0')
    Assert-True 'D-02' 'D' $textOk 'D2: 文本 summary/头部展示同一 RuleVersion，保留只读退出码恒 0 文案'

    # 复用项目已归档的 1.1-fix 基线脚本（阶段 B 证据 backups/），沿用 json_compat.py 的"既有字段零丢失"口径。
    $oldScript = Join-Path $RepoRoot 'deliverables/phase-b-evidence/backups/guard-public-memory-readonly.original-20261119.ps1'
    $oldRun = Invoke-Scanner $oldScript $n
    $newRun = Invoke-Scanner $scanner $n
    $oldTop = @($oldRun.Json.PSObject.Properties.Name)
    $newTop = @($newRun.Json.PSObject.Properties.Name)
    $oldStats = @($oldRun.Json.stats.PSObject.Properties.Name)
    $newStats = @($newRun.Json.stats.PSObject.Properties.Name)
    $oldFinding = @($oldRun.Json.findings | Where-Object { $_.path -eq 'AGENTS.md' } | Select-Object -First 1)
    $newFinding = @($newRun.Json.findings | Where-Object { $_.path -eq 'AGENTS.md' } | Select-Object -First 1)
    $lostTop = @($oldTop | Where-Object { $_ -notin $newTop })
    $lostStats = @($oldStats | Where-Object { $_ -notin $newStats })
    $lostFinding = @($oldFinding.PSObject.Properties.Name | Where-Object { $_ -notin $newFinding.PSObject.Properties.Name })
    $okD3 = ($oldRun.ExitCode -eq 0) -and ($null -ne $oldRun.Json) -and
            ($lostTop.Count -eq 0) -and ($lostStats.Count -eq 0) -and ($lostFinding.Count -eq 0)
    Assert-True 'D-03' 'D' $okD3 ("D3: 对照已归档 1.1-fix 基线脚本，JSON 既有字段零丢失（顶层丢失=$($lostTop -join ',') stats丢失=$($lostStats -join ',') finding丢失=$($lostFinding -join ',')），新增枚举/字段属兼容扩展；oldExit=$($oldRun.ExitCode)")

    $okD4 = ($aRun.ExitCode -eq 0) -and ($cRun.ExitCode -eq 0) -and ($c2Run.ExitCode -eq 0) -and ($nRun.ExitCode -eq 0)
    Assert-True 'D-04' 'D' $okD4 'D4: 命中风险/基线失败/正常夹具均保持只读模式退出码 0'

    # --- E: PS5.1、无写入、异常输入与治理边界 ---
    $tokens = $null; $parseErrors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($scanner, [ref]$tokens, [ref]$parseErrors)
    $psOk = ($PSVersionTable.PSVersion.Major -eq 5) -and ($parseErrors.Count -eq 0)
    Assert-True 'E-01' 'E' $psOk "E1: Windows PowerShell $($PSVersionTable.PSVersion) 实跑，语法解析错误=$($parseErrors.Count)"

    $diffA = Compare-Snapshot $aBefore $aAfter
    $cAfter = Get-TreeSnapshot $c
    $diffC = Compare-Snapshot $cBefore $cAfter
    $noWrite = ($diffA.Count -eq 0) -and ($diffC.Count -eq 0)
    Assert-True 'E-02' 'E' $noWrite ("E2: 扫描前后夹具树哈希一致；差异=$((@($diffA)+@($diffC)) -join ',')")

    $fE3 = Find-Finding $aRun.Json 'unity-project/Library/private_memory.md'
    $e3Ranges = @($aRun.Json.unscannedRanges | Where-Object { $_.target -eq 'unity-project/Library' -and $_.kind -eq 'excluded-dir' })
    $okE3 = ($null -ne $fE3) -and ($fE3.classification -eq 'excluded-dir-candidate') -and ($fE3.riskLevel -eq 'P2') -and
            ($e3Ranges.Count -ge 1) -and (-not ($aRun.StdOut.Contains("$sentinel-E3")))
    Assert-True 'E-03' 'E' $okE3 'E3: Unity 生成目录仅轻量文件名检测 P2，登记排除范围，正文哨兵未出现'

    $unrelated = Join-Path $root 'unrelated-dir'
    New-Item -ItemType Directory -Path $unrelated -Force | Out-Null
    Write-FixtureFile (Join-Path $unrelated 'plain.txt') 'plain text'
    $uRun = Invoke-Scanner $scanner $unrelated
    $gitInfo = @($uRun.Json.scanErrors | Where-Object { $_.category -eq 'git-info-unavailable' })
    $okE4 = ($uRun.ExitCode -eq 0) -and ($null -ne $uRun.Json) -and ($gitInfo.Count -ge 1)
    Assert-True 'E-04' 'E' $okE4 'E4: 无关非 Git 目录不崩溃，显式记录 git-info-unavailable，退出码 0'

    $missingPath = Join-Path $root 'does-not-exist'
    $mRun = Invoke-Scanner $scanner $missingPath
    $okE5 = ($mRun.ExitCode -ne 0) -and ($mRun.StdErr -match 'Resolve-Path')
    Assert-True 'E-05' 'E' $okE5 'E5: 不存在的 -Path 显式失败（非静默成功），不产生报告文件'

    $okE6 = ($aRun.Json.stats.gitOptionalLocksRestored -eq $true) -and ($nRun.Json.stats.gitOptionalLocksRestored -eq $true)
    Assert-True 'E-06' 'E' $okE6 'E6: GIT_OPTIONAL_LOCKS 在报告输出中确认已恢复，避免只读扫描改变调用方 Git 环境'

    $groups = @{}
    foreach ($r in $script:results) {
        if (-not $groups.ContainsKey($r.group)) { $groups[$r.group] = [ordered]@{ total=0; passed=0; failed=0 } }
        $groups[$r.group].total++
        if ($r.passed) { $groups[$r.group].passed++ } else { $groups[$r.group].failed++ }
    }
    $summary = [ordered]@{
        root=$root
        sentinel=$sentinel
        psVersion=$PSVersionTable.PSVersion.ToString()
        total=$script:results.Count
        passed=@($script:results | Where-Object { $_.passed }).Count
        failed=@($script:results | Where-Object { -not $_.passed }).Count
        byGroup=$groups
        results=@($script:results)
    }
    $summary | ConvertTo-Json -Depth 12
    if ($summary.failed -gt 0) { exit 1 }
    exit 0
} catch {
    $err = [ordered]@{ fatal=$true; message=$_.Exception.Message; stack=$_.ScriptStackTrace; results=@($script:results) }
    $err | ConvertTo-Json -Depth 12
    exit 2
} finally {
    if ($null -eq $prevCeiling) {
        Remove-Item Env:\GIT_CEILING_DIRECTORIES -ErrorAction SilentlyContinue
    } else {
        $env:GIT_CEILING_DIRECTORIES = $prevCeiling
    }
    if ((-not $KeepFixtures) -and (Test-Path -LiteralPath $root)) { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
    # 只在自己创建的夹具被清空后，才顺手移除空的 tools/.tmp 容器目录。
    if (-not $KeepFixtures) {
        $fixtureParent = Join-Path $RepoRoot 'tools/.tmp'
        if ((Test-Path -LiteralPath $fixtureParent) -and (@(Get-ChildItem -LiteralPath $fixtureParent -Force).Count -eq 0)) {
            Remove-Item -LiteralPath $fixtureParent -Force -ErrorAction SilentlyContinue
        }
    }
}

#Requires -Version 5.1
# TG-MAINT-04：ci-local-gate.ps1 写入边界负向回归
# 夹具全部建在仓库内 tools/.tmp/ 下（.gitignore），不创建、不写入任何项目外文件；
# 结束只删除自己创建的那一个 guid 目录。
[CmdletBinding()]
param(
    [string]$RepoRoot,
    [switch]$KeepFixtures
)

$ErrorActionPreference = 'Stop'

if (-not $RepoRoot) {
    $scriptPath = $MyInvocation.MyCommand.Path
    if (-not $scriptPath) { $scriptPath = $PSScriptRoot }
    $RepoRoot = Split-Path (Split-Path (Split-Path $scriptPath -Parent) -Parent) -Parent
}
$RepoRoot = [System.IO.Path]::GetFullPath($RepoRoot).TrimEnd([char]'\')

$gateSrc = Join-Path $RepoRoot 'tools/ci-local-gate.ps1'
$guardSrc = Join-Path $RepoRoot 'tools/guard-project-write-boundary.ps1'
if (-not (Test-Path -LiteralPath $gateSrc)) { throw "找不到 ci-local-gate.ps1：$gateSrc" }
if (-not (Test-Path -LiteralPath $guardSrc)) { throw "找不到路径门禁：$guardSrc" }

$fixtureRoot = Join-Path $RepoRoot ('tools/.tmp/ci-gate-tests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixtureRoot -Force | Out-Null

$script:results = [System.Collections.Generic.List[object]]::new()
function Add-Result {
    param([string]$Id, [string]$Group, [bool]$Passed, [string]$Detail)
    $script:results.Add([PSCustomObject][ordered]@{ id = $Id; group = $Group; passed = $Passed; detail = $Detail })
}

function Quote-NativeArg {
    param([string]$Value)
    $v = $Value -replace '(\\*)"', '$1$1\"'
    $v = $v -replace '(\\+)$', '$1$1'
    return '"' + $v + '"'
}

function New-MiniRepo {
    param([string]$Name, [string]$GuardMode)
    $repo = Join-Path $fixtureRoot $Name
    $tools = Join-Path $repo 'tools'
    $proj = Join-Path $repo 'unity-project'
    New-Item -ItemType Directory -Path $tools -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $proj 'ProjectSettings') -Force | Out-Null
    Copy-Item -LiteralPath $gateSrc -Destination (Join-Path $tools 'ci-local-gate.ps1') -Force
    [System.IO.File]::WriteAllText((Join-Path $proj 'ProjectSettings/ProjectVersion.txt'),
        "m_EditorVersion: 6000.3.13f1`r`n", (New-Object System.Text.UTF8Encoding($false)))
    if ($GuardMode -eq 'real') {
        Copy-Item -LiteralPath $guardSrc -Destination (Join-Path $tools 'guard-project-write-boundary.ps1') -Force
    } elseif ($GuardMode -eq 'stub-exit2') {
        [System.IO.File]::WriteAllText((Join-Path $tools 'guard-project-write-boundary.ps1'),
            "# stub guard: 模拟路径不可解析/参数环境错误`r`nexit 2`r`n", (New-Object System.Text.UTF8Encoding($false)))
    } elseif ($GuardMode -eq 'stub-exit1') {
        [System.IO.File]::WriteAllText((Join-Path $tools 'guard-project-write-boundary.ps1'),
            "# stub guard: 模拟路径逃逸 BLOCKED`r`nexit 1`r`n", (New-Object System.Text.UTF8Encoding($false)))
    }
    return $repo
}

function Invoke-Gate {
    param([string]$GatePath, [string[]]$GateArgs)
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'powershell.exe'
    $quoted = ($GateArgs | ForEach-Object { Quote-NativeArg $_ }) -join ' '
    $psi.Arguments = '-NoProfile -ExecutionPolicy Bypass -File ' + (Quote-NativeArg $GatePath) + ' ' + $quoted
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
    return [PSCustomObject]@{ ExitCode = $p.ExitCode; StdOut = $out; StdErr = $err }
}

try {
    # --- A: 门禁脚本缺失 → 立即阻断 ---
    $repoMissing = New-MiniRepo 'repo-missing' 'none'
    $gateMissing = Join-Path $repoMissing 'tools/ci-local-gate.ps1'
    $projMissing = Join-Path $repoMissing 'unity-project'
    $fakeUnity = Join-Path $fixtureRoot 'fake-unity-marker.exe'
    $runA = Invoke-Gate $gateMissing @('-ProjectPath', $projMissing, '-UnityEditorExe', $fakeUnity, '-BoundaryOnly')
    $logsMissing = Join-Path $projMissing 'Logs'
    $aOk = ($runA.ExitCode -eq 1) -and (-not (Test-Path -LiteralPath $logsMissing)) -and (-not (Test-Path -LiteralPath $fakeUnity)) -and ($runA.StdOut -match 'SUMMARY: FAIL')
    Add-Result 'A-01' 'A' $aOk ("门禁脚本缺失 → exit=1、未创建 Logs、未启动 Unity（exit=$($runA.ExitCode) logs=$((Test-Path -LiteralPath $logsMissing))）")

    # --- B: 路径逃逸 → 阻断且不创建外部目录 ---
    $repoReal = New-MiniRepo 'repo-real' 'real'
    $gateReal = Join-Path $repoReal 'tools/ci-local-gate.ps1'
    $projReal = Join-Path $repoReal 'unity-project'
    $escapeProbe = 'D:\TGWorkspace\__ci_gate_escape_probe_should_not_exist'
    $runB1 = Invoke-Gate $gateReal @('-ProjectPath', $escapeProbe, '-UnityEditorExe', $fakeUnity, '-BoundaryOnly')
    $b1Ok = ($runB1.ExitCode -eq 1) -and (-not (Test-Path -LiteralPath $escapeProbe)) -and ($runB1.StdOut -match 'BLOCKED')
    Add-Result 'B-01' 'B' $b1Ok ("项目外 ProjectPath（D:\TGWorkspace\...）→ exit=1、外部目录未创建（exit=$($runB1.ExitCode) exists=$((Test-Path -LiteralPath $escapeProbe))）")

    $dotdotProj = Join-Path $repoReal 'unity-project\..\..\..\TGWorkspace\__dotdot_probe'
    $runB2 = Invoke-Gate $gateReal @('-ProjectPath', $dotdotProj, '-UnityEditorExe', $fakeUnity, '-BoundaryOnly')
    $b2Ok = ($runB2.ExitCode -eq 1) -and (-not (Test-Path -LiteralPath 'D:\TGWorkspace\__dotdot_probe')) -and ($runB2.StdOut -match 'BLOCKED_DOTDOT_SEGMENT')
    Add-Result 'B-02' 'B' $b2Ok ("ProjectPath 含 .. 段逃逸 → exit=1、未创建目录（exit=$($runB2.ExitCode)）")

    # --- C: 路径不可解析 / 门禁执行错误 → 阻断 ---
    $repoStub2 = New-MiniRepo 'repo-stub2' 'stub-exit2'
    $gateStub2 = Join-Path $repoStub2 'tools/ci-local-gate.ps1'
    $projStub2 = Join-Path $repoStub2 'unity-project'
    $runC1 = Invoke-Gate $gateStub2 @('-ProjectPath', $projStub2, '-UnityEditorExe', $fakeUnity, '-BoundaryOnly')
    $logsStub2 = Join-Path $projStub2 'Logs'
    $c1Ok = ($runC1.ExitCode -eq 1) -and (-not (Test-Path -LiteralPath $logsStub2)) -and ($runC1.StdOut -match 'BLOCKED') -and ($runC1.StdOut -match 'exit=2')
    Add-Result 'C-01' 'C' $c1Ok ("门禁 exit=2（路径不可解析/环境错误）→ 仍 exit=1 阻断、未创建 Logs（exit=$($runC1.ExitCode)）")

    $repoStub1 = New-MiniRepo 'repo-stub1' 'stub-exit1'
    $gateStub1 = Join-Path $repoStub1 'tools/ci-local-gate.ps1'
    $projStub1 = Join-Path $repoStub1 'unity-project'
    $runC2 = Invoke-Gate $gateStub1 @('-ProjectPath', $projStub1, '-UnityEditorExe', $fakeUnity, '-BoundaryOnly')
    $logsStub1 = Join-Path $projStub1 'Logs'
    $c2Ok = ($runC2.ExitCode -eq 1) -and (-not (Test-Path -LiteralPath $logsStub1))
    Add-Result 'C-02' 'C' $c2Ok ("门禁 exit=1（BLOCKED）→ exit=1 阻断、未创建 Logs（exit=$($runC2.ExitCode)）")

    # --- D: 通过路径（仅预检）→ 多目标校验、仍不创建输出目录 ---
    $runD = Invoke-Gate $gateReal @('-ProjectPath', $projReal, '-UnityEditorExe', $fakeUnity, '-BoundaryOnly')
    $passCount = ([regex]::Matches($runD.StdOut, 'BOUNDARY: PASS')).Count
    $logsReal = Join-Path $projReal 'Logs'
    $dOk = ($runD.ExitCode -eq 0) -and ($passCount -ge 9) -and (-not (Test-Path -LiteralPath $logsReal)) -and (-not (Test-Path -LiteralPath $fakeUnity))
    Add-Result 'D-01' 'D' $dOk ("全目标 PASS（9 个目标：日志/XML/Builds/Library/Temp）→ exit=0、未创建任何目录、未启动 Unity（exit=$($runD.ExitCode) pass=$passCount logs=$((Test-Path -LiteralPath $logsReal))）")

    $tokens = $null; $parseErrors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($gateReal, [ref]$tokens, [ref]$parseErrors)
    Add-Result 'D-02' 'D' ($parseErrors.Count -eq 0) ("ci-local-gate.ps1 语法解析错误=" + $parseErrors.Count)

    # --- E: BuildScript 构建前门禁与安全常量静态检查 ---
    $buildScript = Join-Path $RepoRoot 'unity-project/Assets/_Project/Scripts/MRS.EditorTools/Editor/BuildScript.cs'
    $buildText = [System.IO.File]::ReadAllText($buildScript, [System.Text.Encoding]::UTF8)
    $gateIdx = $buildText.IndexOf('TryValidateBuildOutputPath(outputPath, projectRoot')
    $buildIdx = $buildText.IndexOf('BuildPipeline.BuildPlayer(options)')
    $e1 = ($gateIdx -gt 0) -and ($buildIdx -gt $gateIdx) -and ($buildText -match 'private static bool Build\(') -and ($buildText -match 'return false;')
    Add-Result 'E-01' 'E' $e1 ("BuildScript.Build 在 BuildPipeline.BuildPlayer 之前执行 TryValidateBuildOutputPath 门禁（gateIdx=$gateIdx buildIdx=$buildIdx）")

    $savePolicy = [System.IO.File]::ReadAllText((Join-Path $RepoRoot 'unity-project/Assets/_Project/Scripts/MRS.Core/Save/SavePathPolicy.cs'), [System.Text.Encoding]::UTF8)
    $e2 = $savePolicy.Contains('IsStrictlyInside(full, Path.GetTempPath())') -and $savePolicy.Contains('指向项目源码目录') -and $savePolicy.Contains('指向真实玩家存档目录')
    Add-Result 'E-02' 'E' $e2 'SavePathPolicy 系统 Temp 隔离判定语义保持不变（未削弱）'

    $tgArt = [System.IO.File]::ReadAllText((Join-Path $RepoRoot 'unity-project/Assets/_Project/Scripts/MRS.EditorTools/Editor/TGArt19SaveIsolationGate.cs'), [System.Text.Encoding]::UTF8)
    $e3 = $tgArt.Contains('PreEntryCancellationRuntimeVerified = false') -and $tgArt.Contains('Path.GetTempPath()')
    Add-Result 'E-03' 'E' $e3 'TG-ART-19 常量 PreEntryCancellationRuntimeVerified=false 与系统 Temp 隔离实现保持不变'

    $groups = @{}
    $passCountTotal = 0
    $failCountTotal = 0
    foreach ($r in $script:results) {
        $g = [string]$r.group
        if (-not $groups.ContainsKey($g)) {
            $groups[$g] = [ordered]@{ total = 0; passed = 0; failed = 0 }
        }
        $groups[$g].total = [int]$groups[$g].total + 1
        if ($r.passed -eq $true) {
            $groups[$g].passed = [int]$groups[$g].passed + 1
            $passCountTotal = $passCountTotal + 1
        } else {
            $groups[$g].failed = [int]$groups[$g].failed + 1
            $failCountTotal = $failCountTotal + 1
        }
    }

    $allResults = @($script:results)
    $summary = [ordered]@{
        task        = 'TG-MAINT-04'
        suite       = 'ci-local-gate-write-boundary'
        repoRoot    = $RepoRoot
        fixtureRoot = $fixtureRoot
        psVersion   = $PSVersionTable.PSVersion.ToString()
        total       = $allResults.Count
        passed      = $passCountTotal
        failed      = $failCountTotal
        byGroup     = $groups
        results     = $allResults
    }
    $summary | ConvertTo-Json -Depth 12
    if ($failCountTotal -gt 0) { exit 1 }
    exit 0
} catch {
    Write-Host ("FATAL-TYPE: " + $_.Exception.GetType().FullName)
    Write-Host ("FATAL-MSG : " + $_.Exception.Message)
    Write-Host ("FATAL-LINE: " + $_.InvocationInfo.ScriptLineNumber)
    Write-Host ("FATAL-TEXT: " + $_.InvocationInfo.Line)
    Write-Host ("FATAL-STK : " + $_.ScriptStackTrace)
    [ordered]@{ fatal = $true; message = $_.Exception.Message; stack = $_.ScriptStackTrace; results = @($script:results) } | ConvertTo-Json -Depth 8
    exit 2
} finally {
    if (-not $KeepFixtures) {
        if (Test-Path -LiteralPath $fixtureRoot) {
            Remove-Item -LiteralPath $fixtureRoot -Recurse -Force -ErrorAction SilentlyContinue
        }
        $tmpParent = Join-Path $RepoRoot 'tools/.tmp'
        if (Test-Path -LiteralPath $tmpParent) {
            if (@(Get-ChildItem -LiteralPath $tmpParent -Force).Count -eq 0) {
                Remove-Item -LiteralPath $tmpParent -Force -ErrorAction SilentlyContinue
            }
        }
    }
}

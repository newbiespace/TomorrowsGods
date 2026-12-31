#Requires -Version 5.1
# TG-MAINT-03：tools/guard-project-write-boundary.ps1 真实回归
# 所有测试夹具都建在仓库内受控目录 tools/.tmp/ 下（该目录已被 .gitignore 忽略），
# 不创建、不写入任何项目外文件；测试结束只删除自己创建的那一个 guid 目录。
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

$guard = Join-Path $RepoRoot 'tools/guard-project-write-boundary.ps1'
if (-not (Test-Path -LiteralPath $guard)) { throw "找不到门禁脚本：$guard" }

$fixtureRoot = Join-Path $RepoRoot ('tools/.tmp/boundary-tests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixtureRoot -Force | Out-Null

$script:results = [System.Collections.Generic.List[object]]::new()
function Add-Result {
    param([string]$Id, [string]$Group, [bool]$Passed, [string]$Detail)
    $script:results.Add([PSCustomObject][ordered]@{ id = $Id; group = $Group; passed = $Passed; detail = $Detail })
}

function Quote-NativeArg {
    # Windows 命令行引用规则：引号前的反斜杠要成对加倍，结尾反斜杠也要加倍，
    # 否则 "D:\" 会被解析成 "D:" —— 这正是尾随分隔符用例要防的坑。
    param([string]$Value)
    $v = $Value -replace '(\\*)"', '$1$1\"'
    $v = $v -replace '(\\+)$', '$1$1'
    return '"' + $v + '"'
}

function Invoke-Guard {
    param([string[]]$Targets, [string]$PathFileArg, [switch]$NoJson)
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'powershell.exe'
    $jsonArg = if ($NoJson) { '' } else { ' -Json' }
    if ($PathFileArg) {
        $psi.Arguments = '-NoProfile -ExecutionPolicy Bypass -File ' + (Quote-NativeArg $guard) + ' -PathFile ' + (Quote-NativeArg $PathFileArg) + $jsonArg
    } else {
        $quoted = ($Targets | ForEach-Object { Quote-NativeArg $_ }) -join ','
        $psi.Arguments = '-NoProfile -ExecutionPolicy Bypass -File ' + (Quote-NativeArg $guard) + ' -Path ' + $quoted + $jsonArg
    }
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
    return [PSCustomObject]@{ ExitCode = $p.ExitCode; StdOut = $out; StdErr = $err; Json = $json }
}

function Get-StatusOf {
    param($Run, [string]$Needle)
    if ($null -eq $Run.Json -or $null -eq $Run.Json.results) { return $null }
    $hit = @($Run.Json.results | Where-Object { $_.path -eq $Needle } | Select-Object -First 1)
    if ($hit.Count -eq 0) { return $null }
    return $hit[0]
}

function Assert-Pass {
    param([string]$Id, [string]$Group, [string]$Target, [string]$Detail)
    $run = Invoke-Guard @($Target)
    $r = Get-StatusOf $run $Target
    $ok = ($run.ExitCode -eq 0) -and ($null -ne $r) -and ($r.status -eq 'PASS') -and ($r.insideRepo -eq $true)
    Add-Result $Id $Group $ok ("$Detail（exit=$($run.ExitCode) status=$($r.status) reason=$($r.reason)）")
}

function Assert-Blocked {
    param([string]$Id, [string]$Group, [string]$Target, [string]$ExpectReason, [string]$Detail)
    $run = Invoke-Guard @($Target)
    $r = Get-StatusOf $run $Target
    $reasonOk = if ($ExpectReason) { ($null -ne $r) -and ($r.reason -eq $ExpectReason) } else { ($null -ne $r) -and ($r.status -eq 'BLOCKED') }
    $ok = ($run.ExitCode -eq 1) -and ($null -ne $r) -and ($r.status -eq 'BLOCKED') -and $reasonOk
    Add-Result $Id $Group $ok ("$Detail（exit=$($run.ExitCode) status=$($r.status) reason=$($r.reason)）")
}

try {
    # --- A: 授权根内一律 PASS ---
    Assert-Pass 'A-01' 'A' (Join-Path $RepoRoot 'README.md') '仓库根下已有文件'
    Assert-Pass 'A-02' 'A' (Join-Path $RepoRoot 'unity-project/Logs/gate_smoke_x.log') '项目内 Logs 下未创建的日志'
    Assert-Pass 'A-03' 'A' (Join-Path $RepoRoot 'unity-project/Builds/ManualAcceptance/TG-DEV-28/x.exe') '项目内 Builds 深层构建产物'
    Assert-Pass 'A-04' 'A' (Join-Path $fixtureRoot 'temp/scratch.txt') '项目内受控临时目录'
    Assert-Pass 'A-05' 'A' 'unity-project/Logs' '相对授权根的相对路径'

    # --- B: 项目外一律 BLOCKED ---
    Assert-Blocked 'B-01' 'B' 'D:\TGWorkspace\AcceptancePlayer\x.txt' $null 'TGWorkspace 外部目录'
    Assert-Blocked 'B-02' 'B' 'D:\TGWorkspace' $null 'TGWorkspace 根'
    Assert-Blocked 'B-03' 'B' 'D:\' $null 'D 盘根目录'
    Assert-Blocked 'B-04' 'B' (Join-Path $env:TEMP 'tg-boundary/x.txt') $null '用户系统 Temp'
    Assert-Blocked 'B-05' 'B' (Join-Path $env:LOCALAPPDATA 'tg-boundary/x.txt') $null 'LOCALAPPDATA'
    Assert-Blocked 'B-06' 'B' (Join-Path $env:APPDATA 'tg-boundary/x.txt') $null 'APPDATA'
    Assert-Blocked 'B-07' 'B' (Join-Path ([Environment]::GetFolderPath('UserProfile')) 'Downloads/x.txt') $null '用户 Downloads'
    Assert-Blocked 'B-08' 'B' '\\server\share\x.txt' 'BLOCKED_UNC_OR_DEVICE_PATH' 'UNC 路径'
    Assert-Blocked 'B-09' 'B' '\\?\D:\TGWorkspace\x.txt' 'BLOCKED_UNC_OR_DEVICE_PATH' '设备路径前缀'

    # --- C: 边界绕过防护 ---
    $evil = $RepoRoot + '-evil\x.txt'
    Assert-Blocked 'C-01' 'C' $evil $null '同前缀兄弟目录不得被 StartsWith 放行'
    Assert-Blocked 'C-02' 'C' '..\TGWorkspace\x.txt' 'BLOCKED_DOTDOT_SEGMENT' '相对路径 .. 逃逸'
    Assert-Blocked 'C-03' 'C' (Join-Path $RepoRoot 'unity-project\..\..\TGWorkspace\x.txt') 'BLOCKED_DOTDOT_SEGMENT' '绝对路径内嵌 .. 逃逸'
    Assert-Blocked 'C-04' 'C' 'D:\GitHub\Tomorrow-s-Gods\..\TGWorkspace\x.txt' 'BLOCKED_DOTDOT_SEGMENT' '非法路径不得被静默规范化为合法路径'

    $upper = (Join-Path $RepoRoot 'README.md').ToUpperInvariant()
    Assert-Pass 'C-05' 'C' $upper '大小写变体不得绕过（Windows 大小写不敏感，仍判在根内）'
    $trail = $RepoRoot + '\unity-project\'
    Assert-Pass 'C-06' 'C' $trail '尾随分隔符不得影响判定'
    Assert-Blocked 'C-07' 'C' 'D:\TGWorkspace\' $null '外部路径带尾随分隔符仍 BLOCKED'

    # --- D: 重解析点（junction）逃逸 ---
    $junction = Join-Path $fixtureRoot 'link-to-drive'
    try {
        New-Item -ItemType Junction -Path $junction -Target 'D:\' -Force | Out-Null
        $junctionOk = $true
    } catch {
        $junctionOk = $false
    }
    if ($junctionOk) {
        Assert-Blocked 'D-01' 'D' (Join-Path $junction 'TGWorkspace\x.txt') 'BLOCKED_REPARSE_ESCAPE' 'junction 指向项目外，解析后逃逸'
        Assert-Pass 'D-02' 'D' (Join-Path $fixtureRoot 'temp/plain.txt') '同一夹具内的普通目录仍 PASS（不因邻接 junction 误伤）'
    } else {
        Add-Result 'D-01' 'D' $false '无法创建 junction（环境限制），junction 逃逸用例未执行'
    }

    # --- E: 只读性与输出契约 ---
    $before = @(Get-ChildItem -LiteralPath 'D:\GitHub' -Force | Select-Object -ExpandProperty Name)
    $probe = 'D:\TGWorkspace\__boundary_probe_should_not_exist'
    $runProbe = Invoke-Guard @($probe)
    $after = @(Get-ChildItem -LiteralPath 'D:\GitHub' -Force | Select-Object -ExpandProperty Name)
    $noCreate = (-not (Test-Path -LiteralPath $probe)) -and (($before -join '|') -eq ($after -join '|'))
    Add-Result 'E-01' 'E' $noCreate ("判定过程不创建任何文件；probe 存在=" + (Test-Path -LiteralPath $probe) + "，D:\GitHub 列表变化=" + (($before -join '|') -ne ($after -join '|')))

    $batchFile = Join-Path $fixtureRoot 'batch-request.json'
    $batchPaths = @((Join-Path $RepoRoot 'README.md'), 'D:\TGWorkspace\x.txt')
    [System.IO.File]::WriteAllText($batchFile, ($batchPaths | ConvertTo-Json), (New-Object System.Text.UTF8Encoding($false)))
    $batch = Invoke-Guard -PathFileArg $batchFile
    $multiOk = ($batch.ExitCode -eq 1) -and ($batch.Json.verdict -eq 'BLOCKED') -and ($batch.Json.checked -eq 2) -and ($batch.Json.blocked -eq 1)
    Add-Result 'E-02' 'E' $multiOk ("混合批量（-PathFile）：1 PASS + 1 BLOCKED → 整体 BLOCKED 且退出码 1（exit=$($batch.ExitCode) verdict=$($batch.Json.verdict) checked=$($batch.Json.checked) blocked=$($batch.Json.blocked)）")

    $textRun = Invoke-Guard @('D:\TGWorkspace\x.txt') -NoJson
    $textOk = ($textRun.ExitCode -eq 1) -and ($textRun.StdOut -match 'BOUNDARY: BLOCKED') -and ($textRun.StdOut -match 'BLOCKED_EXTERNAL_PATH_NOT_AUTHORIZED')
    Add-Result 'E-03' 'E' $textOk '文本模式输出明确 PASS/BLOCKED 与原因码'

    $rootRun = Invoke-Guard @((Join-Path $RepoRoot 'README.md'))
    $rootOk = ($rootRun.Json.authorizedRoot -ieq $RepoRoot)
    Add-Result 'E-04' 'E' $rootOk ("自动识别授权根 = git 仓库根（$($rootRun.Json.authorizedRoot)）")

    $tokens = $null; $parseErrors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($guard, [ref]$tokens, [ref]$parseErrors)
    Add-Result 'E-05' 'E' ($parseErrors.Count -eq 0) ("门禁脚本语法解析错误=" + $parseErrors.Count)

    $groups = @{}
    $passCount = 0
    $failCount = 0
    foreach ($r in $script:results) {
        $g = [string]$r.group
        if (-not $groups.ContainsKey($g)) {
            $groups[$g] = [ordered]@{ total = 0; passed = 0; failed = 0 }
        }
        $groups[$g].total = [int]$groups[$g].total + 1
        if ($r.passed -eq $true) {
            $groups[$g].passed = [int]$groups[$g].passed + 1
            $passCount = $passCount + 1
        } else {
            $groups[$g].failed = [int]$groups[$g].failed + 1
            $failCount = $failCount + 1
        }
    }

    $allResults = @($script:results)
    $summary = [ordered]@{
        task        = 'TG-MAINT-03'
        suite       = 'guard-project-write-boundary'
        repoRoot    = $RepoRoot
        fixtureRoot = $fixtureRoot
        psVersion   = $PSVersionTable.PSVersion.ToString()
        total       = $allResults.Count
        passed      = $passCount
        failed      = $failCount
        byGroup     = $groups
        results     = $allResults
    }
    $summary | ConvertTo-Json -Depth 12
    if ($failCount -gt 0) { exit 1 }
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

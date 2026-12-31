# 本地交付门禁（P0-CI 阶段一）：G1 编译 → G3 冒烟 → G4 存量回归（EditMode + PlayMode）
# 用法：powershell -File tools/ci-local-gate.ps1 [-UnityEditorExe 路径] [-Only smoke|edit|play]
# 设计约定：
#   - 三步都通过 Unity batchmode 无头执行，任一步失败立即退出码非 0；
#   - 后续接 GitHub Actions（自托管 runner）时，workflow 只需调用本脚本，不重写逻辑；
#   - PlayMode 测试会自己关掉 SaveSystem 的自动存档（见 DialogueInputPlayModeTests），
#     但仍建议保存真实存档后再跑大批次。

param(
    [string]$UnityEditorExe = "",
    [string]$ProjectPath = "",
    [ValidateSet("all", "smoke", "edit", "play")]
    [string]$Only = "all",
    # 仅供回归测试注入：替换默认门禁脚本路径（缺失即阻断）。
    [string]$BoundaryGuardPath = "",
    # 仅供回归测试：只执行写入边界预检，不发现/不启动 Unity，不创建输出目录。
    [switch]$BoundaryOnly
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $ProjectPath) { $ProjectPath = Join-Path $repoRoot "unity-project" }

$logDir = Join-Path $ProjectPath "Logs"
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$failures = @()

# —— 预检：写入边界（AGENTS.md §9「项目授权目录与外部写入硬门禁」）——
# fail-closed：门禁脚本缺失、执行错误或任一目标路径未通过，都立即阻断；
# 不启动 Unity、不创建任何输出目录（含 Logs / Builds / Library / Temp）。
if (-not $BoundaryGuardPath) { $BoundaryGuardPath = Join-Path $repoRoot "tools/guard-project-write-boundary.ps1" }
if (-not (Test-Path -LiteralPath $BoundaryGuardPath -PathType Leaf)) {
    Write-Host ("[门禁] SUMMARY: FAIL（写入边界门禁脚本缺失：" + $BoundaryGuardPath + "；按 AGENTS.md §9 fail-closed 阻断，未启动 Unity）") -ForegroundColor Red
    exit 1
}

# 实际会被本次执行写入/更新的路径：日志目录、各步骤日志与测试 XML、构建目录，以及 Unity 工程写盘目录。
$boundaryTargets = @(
    $logDir,
    (Join-Path $logDir "gate_smoke_$stamp.log"),
    (Join-Path $logDir "gate_edit_$stamp.log"),
    (Join-Path $logDir "gate_edit_$stamp.xml"),
    (Join-Path $logDir "gate_play_$stamp.log"),
    (Join-Path $logDir "gate_play_$stamp.xml"),
    (Join-Path $ProjectPath "Builds"),
    (Join-Path $ProjectPath "Library"),
    (Join-Path $ProjectPath "Temp")
)

Write-Host "`n===== [门禁] 写入边界预检 =====" -ForegroundColor Cyan
$boundaryFailed = $false
foreach ($target in $boundaryTargets) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $BoundaryGuardPath -Path $target
    if ($LASTEXITCODE -ne 0) {
        Write-Host ("[门禁] 写入边界 BLOCKED（exit={0}）：{1}" -f $LASTEXITCODE, $target) -ForegroundColor Red
        $boundaryFailed = $true
    }
}
if ($boundaryFailed) {
    Write-Host "[门禁] SUMMARY: FAIL（写入边界预检未通过，未启动 Unity，未创建任何输出目录）" -ForegroundColor Red
    exit 1
}
if ($BoundaryOnly) {
    Write-Host "[门禁] SUMMARY: PASS（仅写入边界预检，未启动 Unity）" -ForegroundColor Green
    exit 0
}

if (-not $UnityEditorExe) {
    $candidates = @()
    if ($env:UNITY_EDITOR_PATH -and (Test-Path $env:UNITY_EDITOR_PATH)) {
        $candidates += $env:UNITY_EDITOR_PATH
    }
    $versionFile = Join-Path $ProjectPath "ProjectSettings/ProjectVersion.txt"
    $version = (Select-String -Path $versionFile -Pattern "m_EditorVersion: (\S+)").Matches[0].Groups[1].Value
    foreach ($root in @("C:\Program Files\Unity\Hub\Editor", "D:\Program Files\Unity\Hub\Editor")) {
        $exe = Join-Path $root "$version\Editor\Unity.exe"
        if (Test-Path $exe) { $candidates += $exe }
    }
    # 非标准安装路径：问 Unity Hub CLI（%LOCALAPPDATA%\Unity\bin\unity.exe，2.x Hub 自带）。
    # 输出是制表符分列的表格（无 JSON 模式），按 tab 切列才能保住含空格的安装路径。
    if ($candidates.Count -eq 0) {
        $hubCli = Join-Path $env:LOCALAPPDATA "Unity\bin\unity.exe"
        if (Test-Path $hubCli) {
            $row = & $hubCli editors list 2>$null | Where-Object { $_ -match "^\s*$([regex]::Escape($version))\s" } | Select-Object -First 1
            if ($row) {
                $m = [regex]::Match($row, '[A-Za-z]:[^	]*Unity\.exe')
                if ($m.Success -and (Test-Path $m.Value)) { $candidates += $m.Value }
            }
        }
    }
    if ($candidates.Count -eq 0) {
        Write-Host "[门禁] 找不到 Unity $version 编辑器。用 -UnityEditorExe 或环境变量 UNITY_EDITOR_PATH 指定。" -ForegroundColor Red
        exit 2
    }
    $UnityEditorExe = $candidates[0]
}

New-Item -ItemType Directory -Force -Path $logDir | Out-Null

function Invoke-UnityStep {
    param([string]$Name, [string[]]$ExtraArgs, [string]$LogFile)
    Write-Host "`n===== [门禁] $Name =====" -ForegroundColor Cyan
    $common = @("-batchmode", "-projectPath", $ProjectPath, "-logFile", $LogFile)
    & $UnityEditorExe @common @ExtraArgs | Out-Null
    $code = $LASTEXITCODE
    Write-Host "[门禁] $Name 退出码：$code"
    return $code
}

# —— G1+G3：编译与内容冒烟（executeMethod 进进程即先完成编译，0 错误才会执行到方法体）
if ($Only -in @("all", "smoke")) {
    $log = Join-Path $logDir "gate_smoke_$stamp.log"
    $code = Invoke-UnityStep "G1+G3 编译与内容冒烟" @(
        "-executeMethod", "MRS.EditorTools.QualityAssurance.QaSmokeTest.RunBatchSmoke", "-quit", "-nographics"
    ) $log
    $report = Get-ChildItem (Join-Path $logDir "QA_Smoke_*.md") -ErrorAction SilentlyContinue |
              Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($report) {
        $summary = Select-String -Path $report.FullName -Pattern "^SUMMARY: (\w+)"
        Write-Host "[门禁] 冒烟报告：$($report.Name) → $($summary.Matches[0].Groups[1].Value)（详见报告）"
    }
    if ($code -ne 0) { $failures += "冒烟（exit=$code，日志 $log）" }
}

# —— G4：存量回归。test-framework 1.6.0 的 TestStarter 只认 -runTests/-runEditorTests，
#     且绝不能带 -quit —— 原生 quit 会抢在测试回调前退出（表现：加载完即 Shut down、exit=1、零测试）。
#     退出码与结果 XML 由测试框架自己写（实测 6000.3.13f1：EditMode 31 例 1.6s）。
if ($Only -in @("all", "edit")) {
    $xml = Join-Path $logDir "gate_edit_$stamp.xml"
    $code = Invoke-UnityStep "G4 EditMode 回归" @(
        "-runTests", "-testPlatform", "EditMode", "-testResults", $xml, "-nographics"
    ) (Join-Path $logDir "gate_edit_$stamp.log")
    if ($code -ne 0) { $failures += "EditMode（exit=$code）" }
    if (Test-Path $xml) {
        $r = [xml](Get-Content $xml -Raw)
        $total = [int]$r."test-run".total; $failed = [int]$r."test-run".failed
        Write-Host "[门禁] EditMode：$($total - $failed)/$total 通过"
        if ($failed -gt 0) { $failures += "EditMode 有 $failed 例失败" }
    } elseif ($code -eq 0) { $failures += "EditMode 结果 XML 缺失" }
}

if ($Only -in @("all", "play")) {
    $xml = Join-Path $logDir "gate_play_$stamp.xml"
    $code = Invoke-UnityStep "G4 PlayMode 回归" @(
        "-runTests", "-testPlatform", "PlayMode", "-testResults", $xml
    ) (Join-Path $logDir "gate_play_$stamp.log")
    if ($code -ne 0) { $failures += "PlayMode（exit=$code）" }
    if (Test-Path $xml) {
        $r = [xml](Get-Content $xml -Raw)
        $total = [int]$r."test-run".total; $failed = [int]$r."test-run".failed
        Write-Host "[门禁] PlayMode：$($total - $failed)/$total 通过"
        if ($failed -gt 0) { $failures += "PlayMode 有 $failed 例失败" }
    } elseif ($code -eq 0) { $failures += "PlayMode 结果 XML 缺失" }
}

Write-Host ""
if ($failures.Count -eq 0) {
    Write-Host "[门禁] SUMMARY: PASS" -ForegroundColor Green
    exit 0
} else {
    Write-Host "[门禁] SUMMARY: FAIL" -ForegroundColor Red
    foreach ($f in $failures) { Write-Host "  · $f" }
    exit 1
}

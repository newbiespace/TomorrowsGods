param(
    [Parameter(Mandatory=$true)][string]$Session,
    [ValidateSet('PASS','FAIL','BLOCKED','TIMEOUT')][string]$Expect = 'PASS',
    [int]$TimeoutSec = 180
)

$ErrorActionPreference = 'Stop'
$exe = '<TEST_ROOT>/Build/Windows/TGDev25Player.exe'
$logRoot = '<TEST_ROOT>/Logs'
$resultRoot = '<TEST_ROOT>/Results'
$playerLog = Join-Path $logRoot ("player_" + $Session + ".log")
$probeLog = Join-Path $logRoot ("probe_" + $Session + ".log")
$resultFile = Join-Path $resultRoot ($Session + ".result.json")
$receiptFile = Join-Path $resultRoot ($Session + ".driver.json")
$expectedExit = @{ PASS = 0; FAIL = 10; BLOCKED = 11; TIMEOUT = 12 }

function Stop-TG25Player {
    $procs = Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
    foreach ($p in $procs) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
}

function Read-ResultFile {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    try { return (Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json) } catch { return $null }
}

foreach ($path in @($playerLog, $probeLog, $resultFile, $receiptFile)) {
    if (Test-Path -LiteralPath $path) { throw "TG25_DRIVER_SESSION_EXISTS $path" }
}
if (-not (Test-Path -LiteralPath $exe)) { throw "TG25_DRIVER_EXE_MISSING $exe" }
New-Item -ItemType Directory -Path $logRoot -Force | Out-Null
New-Item -ItemType Directory -Path $resultRoot -Force | Out-Null

Stop-TG25Player
$arguments = @(
    '--tg25-session', $Session,
    '--tg25-scenario', 'visual',
    '--tg25-global-timeout', ([string]$TimeoutSec),
    '-logFile', $playerLog,
    '-screen-fullscreen', '0',
    '-screen-width', '1280',
    '-screen-height', '720'
)
$process = Start-Process -FilePath $exe -ArgumentList $arguments -PassThru
$result = $null
$killed = $false
$deadline = (Get-Date).AddSeconds($TimeoutSec + 10)
while ((Get-Date) -lt $deadline) {
    $result = Read-ResultFile -Path $resultFile
    if ($result -and $result.state -in @('PASS','FAIL','BLOCKED','TIMEOUT')) { break }
    if ($process.HasExited) { break }
    Start-Sleep -Milliseconds 250
}
if (-not $process.HasExited) {
    $graceDeadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $graceDeadline -and -not $process.HasExited) { Start-Sleep -Milliseconds 200 }
    if (-not $process.HasExited) {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        $killed = $true
    }
}
$process.WaitForExit(5000) | Out-Null
if (-not $result) { $result = Read-ResultFile -Path $resultFile }
$exitCode = if ($process.HasExited) { $process.ExitCode } else { -999 }

$probeText = if (Test-Path -LiteralPath $probeLog) { Get-Content -LiteralPath $probeLog -Raw } else { '' }
$hasPass = $probeText -match 'SCENARIO_PASS'
$hasFail = $probeText -match 'SCENARIO_FAIL|WAIT_FAIL|SCENARIO_TIMEOUT|SCENARIO_BLOCKED|PASS_IGNORED_TERMINAL'
$hasRuntime = $probeText -match 'RUNTIME_ERROR'
$hasSerialization = $probeText -match 'SERIALIZATION_CONTEXT|different serialization layout'
$resultState = if ($result) { [string]$result.state } else { 'MISSING' }
$ack = 'PASS'
$reason = ''

if (-not $result) {
    if ($Expect -ne 'PASS' -and -not $hasPass -and $exitCode -ne 0) {
        $ack = 'PASS'; $reason = 'MISSING_RESULT_CORRECTLY_REJECTED'
    } else { $ack = 'FAIL'; $reason = 'MISSING_RESULT_FILE' }
}
elseif ($resultState -notin @('PASS','FAIL','BLOCKED','TIMEOUT')) { $ack = 'FAIL'; $reason = 'NON_TERMINAL_RESULT' }
elseif ($result.schema -ne 'tg25.result.v1') { $ack = 'FAIL'; $reason = 'RESULT_SCHEMA_MISMATCH' }
elseif ($resultState -ne $Expect) { $ack = 'FAIL'; $reason = "RESULT_STATE_MISMATCH expected=$Expect actual=$resultState" }
elseif ($killed -and $resultState -eq 'PASS') { $ack = 'FAIL'; $reason = 'PROCESS_KILLED_AFTER_PASS' }
elseif ($exitCode -ne $expectedExit[$resultState]) { $ack = 'FAIL'; $reason = "EXIT_CODE_MISMATCH state=$resultState expected=$($expectedExit[$resultState]) actual=$exitCode" }
elseif ($Expect -eq 'PASS' -and $hasFail) { $ack = 'FAIL'; $reason = 'FAILURE_MARKER_WITH_PASS_EXPECTATION' }
elseif ($Expect -ne 'PASS' -and $hasPass) { $ack = 'FAIL'; $reason = 'PASS_MARKER_WITH_FAILURE_EXPECTATION' }
elseif ($Expect -eq 'PASS' -and $hasRuntime) { $ack = 'FAIL'; $reason = 'RUNTIME_ERROR_WITH_PASS_EXPECTATION' }
elseif ($Expect -eq 'PASS' -and $hasSerialization) { $ack = 'FAIL'; $reason = 'SERIALIZATION_MISMATCH_WITH_PASS_EXPECTATION' }
elseif ($Expect -eq 'PASS' -and $result.assertionCount -and $result.failedAssertionCount -gt 0) { $ack = 'FAIL'; $reason = 'FAILED_ASSERTIONS_IN_RESULT' }
elseif ($Expect -eq 'PASS' -and $result.runtimeErrorCount -gt 0) { $ack = 'FAIL'; $reason = 'RUNTIME_ERROR_COUNT_IN_RESULT' }
elseif ($Expect -eq 'PASS' -and ($result.formalVariantCount -ne 0 -or $result.missingVariantCount -ne 4)) { $ack = 'FAIL'; $reason = 'VARIANT_COUNT_MISMATCH' }
elseif ($Expect -eq 'PASS' -and $result.genericPortraitCount -ne 3) { $ack = 'FAIL'; $reason = 'GENERIC_PORTRAIT_COUNT_MISMATCH' }
elseif ($Expect -eq 'PASS' -and $result.uiClickCount -lt 8) { $ack = 'FAIL'; $reason = 'UI_CLICK_COUNT_TOO_LOW' }

$resultHash = if (Test-Path -LiteralPath $resultFile) { (Get-FileHash -LiteralPath $resultFile -Algorithm SHA256).Hash } else { '' }
$receipt = [ordered]@{
    schema = 'tg25.driver.v1'
    session = $Session
    scenario = 'visual'
    expect = $Expect
    ack = $ack
    reason = $reason
    resultState = $resultState
    resultReason = if ($result) { [string]$result.reason } else { '' }
    runId = if ($result) { [string]$result.runId } else { '' }
    exitCode = $exitCode
    killed = $killed
    hasPassMarker = $hasPass
    hasFailureMarker = $hasFail
    hasRuntimeError = $hasRuntime
    hasSerializationMismatch = $hasSerialization
    resultFile = $resultFile
    resultSha256 = $resultHash
    probeLog = $probeLog
    playerLog = $playerLog
    assertionCount = if ($result) { [int]$result.assertionCount } else { 0 }
    failedAssertionCount = if ($result) { [int]$result.failedAssertionCount } else { 0 }
    runtimeErrorCount = if ($result) { [int]$result.runtimeErrorCount } else { 0 }
    formalVariantCount = if ($result) { [int]$result.formalVariantCount } else { 0 }
    missingVariantCount = if ($result) { [int]$result.missingVariantCount } else { 0 }
    genericPortraitCount = if ($result) { [int]$result.genericPortraitCount } else { 0 }
    uiClickCount = if ($result) { [int]$result.uiClickCount } else { 0 }
    screenshotAttempts = if ($result) { [int]$result.screenshotAttempts } else { 0 }
    screenshotSuccesses = if ($result) { [int]$result.screenshotSuccesses } else { 0 }
}
$receipt | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $receiptFile -Encoding UTF8
"TG25_DRIVER_ACK ack=$ack expect=$Expect state=$resultState exit=$exitCode reason=$reason"
if ($ack -eq 'PASS') { exit 0 } else { exit 1 }

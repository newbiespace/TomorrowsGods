param(
    [Parameter(Mandatory=$true)][string]$Session,
    [Parameter(Mandatory=$true)][string]$Scenario,
    [ValidateSet('PASS','FAIL','BLOCKED','TIMEOUT')][string]$Expect = 'PASS',
    [int]$TimeoutSec = 120,
    [switch]$AllowRuntimeErrors
)

$ErrorActionPreference = 'Stop'
$exe = '<TEST_ROOT>/SerializationExp/Build/NoSkinConfig/TGDev19NoSkinConfig.exe'
$logRoot = '<TEST_ROOT>/Logs'
$resultRoot = '<TEST_ROOT>/Results'
$playerLog = Join-Path $logRoot ("player_" + $Session + ".log")
$probeLog = Join-Path $logRoot ("probe_" + $Session + ".log")
$resultFile = Join-Path $resultRoot ($Session + ".result.json")
$receiptFile = Join-Path $resultRoot ($Session + ".driver.json")
$expectedExit = @{ PASS = 0; FAIL = 10; BLOCKED = 11; TIMEOUT = 12 }

function Stop-TG18Player {
    $procs = Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
    foreach ($p in $procs) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
}

function Read-ResultFile {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    try { return (Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json) } catch { return $null }
}

foreach ($path in @($playerLog, $probeLog, $resultFile, $receiptFile)) {
    if (Test-Path -LiteralPath $path) { throw "TG18_DRIVER_SESSION_EXISTS $path" }
}
if (-not (Test-Path -LiteralPath $exe)) { throw "TG18_DRIVER_EXE_MISSING $exe" }
New-Item -ItemType Directory -Path $logRoot -Force | Out-Null
New-Item -ItemType Directory -Path $resultRoot -Force | Out-Null

Stop-TG18Player
$arguments = @(
    '--tg18-session', $Session,
    '--tg18-scenario', $Scenario,
    '--tg18-global-timeout', ([string]$TimeoutSec),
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
$exitCode = if ($process.HasExited) { $process.ExitCode } else { -999 }

$probeText = if (Test-Path -LiteralPath $probeLog) { Get-Content -LiteralPath $probeLog -Raw } else { '' }
$playerText = if (Test-Path -LiteralPath $playerLog) { Get-Content -LiteralPath $playerLog -Raw } else { '' }
$hasPass = $probeText -match 'SCENARIO_PASS'
$hasFail = $probeText -match 'SCENARIO_FAIL|WAIT_FAIL|SCENARIO_TIMEOUT|SCENARIO_BLOCKED|PASS_IGNORED_TERMINAL'
$hasRuntime = $probeText -match 'RUNTIME_ERROR'
$hasSerialization = $probeText -match 'SERIALIZATION_CONTEXT|different serialization layout'
$resultState = if ($result) { [string]$result.state } else { 'MISSING' }
$reason = ''
$ack = 'PASS'

if (-not $result) {
    if ($Expect -ne 'PASS' -and -not $hasPass -and $exitCode -ne 0) {
        $ack = 'PASS'; $reason = 'MISSING_RESULT_CORRECTLY_REJECTED'
    } else { $ack = 'FAIL'; $reason = 'MISSING_RESULT_FILE' }
}
elseif ($resultState -notin @('PASS','FAIL','BLOCKED','TIMEOUT')) { $ack = 'FAIL'; $reason = 'NON_TERMINAL_RESULT' }
elseif ($resultState -ne $Expect) { $ack = 'FAIL'; $reason = "RESULT_STATE_MISMATCH expected=$Expect actual=$resultState" }
elseif ($killed -and $resultState -eq 'PASS') { $ack = 'FAIL'; $reason = 'PROCESS_KILLED_AFTER_PASS' }
elseif ($exitCode -ne $expectedExit[$resultState]) { $ack = 'FAIL'; $reason = "EXIT_CODE_MISMATCH state=$resultState expected=$($expectedExit[$resultState]) actual=$exitCode" }
elseif ($Expect -eq 'PASS' -and $hasFail) { $ack = 'FAIL'; $reason = 'FAILURE_MARKER_WITH_PASS_EXPECTATION' }
elseif ($Expect -ne 'PASS' -and $hasPass) { $ack = 'FAIL'; $reason = 'PASS_MARKER_WITH_FAILURE_EXPECTATION' }
elseif ($Expect -eq 'PASS' -and $hasRuntime -and -not $AllowRuntimeErrors) { $ack = 'FAIL'; $reason = 'RUNTIME_ERROR_WITH_PASS_EXPECTATION' }
elseif ($Expect -eq 'PASS' -and $hasSerialization) { $ack = 'FAIL'; $reason = 'SERIALIZATION_MISMATCH_WITH_PASS_EXPECTATION' }
elseif ($Expect -eq 'PASS' -and $result.assertionCount -and $result.failedAssertionCount -gt 0) { $ack = 'FAIL'; $reason = 'FAILED_ASSERTIONS_IN_RESULT' }

$resultHash = if (Test-Path -LiteralPath $resultFile) { (Get-FileHash -LiteralPath $resultFile -Algorithm SHA256).Hash } else { '' }
$receipt = [ordered]@{
    schema = 'tg18.driver.v1'
    session = $Session
    scenario = $Scenario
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
}
$receipt | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $receiptFile -Encoding UTF8
"TG18_DRIVER_ACK ack=$ack expect=$Expect state=$resultState exit=$exitCode reason=$reason"
if ($ack -eq 'PASS') { exit 0 } else { exit 1 }

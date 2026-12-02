$script:TG16Exe = '<TEST_ROOT>\Build\Windows\TGDev16Player.exe'
$script:TG16LogRoot = '<TEST_ROOT>\Logs'
$script:TG16SaveRoot = Join-Path (Split-Path $env:LOCALAPPDATA -Parent) 'LocalLow\TGDev16Isolated\PrologueFlow'

function TG16-LogPath([string]$Session) {
    Join-Path $script:TG16LogRoot ("probe_" + $Session + ".log")
}

function TG16-Start([string]$Session, [string]$Scenario) {
    $probeLog = TG16-LogPath $Session
    $playerLog = Join-Path $script:TG16LogRoot ("Player_" + $Session + ".log")
    # Do not delete prior logs; each run uses a unique session and appends evidence.
    $argList = @(
        '--tg16-session', $Session,
        '--tg16-scenario', $Scenario,
        '-logFile', $playerLog,
        '-screen-fullscreen', '0',
        '-screen-width', '1280',
        '-screen-height', '720'
    )
    $p = Start-Process -FilePath $script:TG16Exe -ArgumentList $argList -PassThru
    for ($i = 0; $i -lt 80; $i++) {
        $p.Refresh()
        if ($p.MainWindowHandle -ne [IntPtr]::Zero) { break }
        Start-Sleep -Milliseconds 250
    }
    return $p
}

function TG16-WaitScenario([string]$Session, [int]$Seconds = 240) {
    $path = TG16-LogPath $Session
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path -LiteralPath $path) {
            $line = Get-Content -LiteralPath $path -Tail 20 | Where-Object {
                $_ -match 'SCENARIO_PASS|SCENARIO_FAIL'
            } | Select-Object -Last 1
            if ($line) { return $line }
        }
        Start-Sleep -Milliseconds 500
    }
    throw ("TG16-WaitScenario timeout: " + $Session)
}

function TG16-Stop([System.Diagnostics.Process]$Proc) {
    if ($null -eq $Proc) { return }
    $Proc.Refresh()
    if ($Proc.HasExited) { return }
    $null = $Proc.CloseMainWindow()
    if (-not $Proc.WaitForExit(5000)) { Stop-Process -Id $Proc.Id -Force }
}

function TG16-Run([string]$Session, [string]$Scenario, [int]$Seconds = 240) {
    $p = TG16-Start $Session $Scenario
    try {
        $result = TG16-WaitScenario $Session $Seconds
        Write-Output $result
        return $result
    }
    finally {
        TG16-Stop $p
        Start-Sleep -Milliseconds 500
    }
}

function TG16-Saves([string]$Tag) {
    if (-not (Test-Path -LiteralPath $script:TG16SaveRoot)) {
        Write-Output ("SAVES " + $Tag + " missing-root=" + $script:TG16SaveRoot)
        return
    }
    Get-ChildItem -LiteralPath $script:TG16SaveRoot -Filter 'save_*.json' -File | ForEach-Object {
        Write-Output ("SAVE " + $Tag + " " + $_.Name + " bytes=" + $_.Length + " sha256=" + (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())
    }
}

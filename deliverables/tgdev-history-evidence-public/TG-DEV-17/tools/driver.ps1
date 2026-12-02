$ErrorActionPreference = 'Stop'
$exe = '<TEST_ROOT>/Build/Windows/TGDev17Player.exe'
$logRoot = '<TEST_ROOT>/Logs'
$saveRoot = Join-Path (Split-Path $env:LOCALAPPDATA -Parent) 'LocalLow\TGDev17Isolated\Chapter1Flow'

function TG17-Stop {
    $procs = Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
    foreach ($p in $procs) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
}

function TG17-Run {
    param([string]$Session, [string]$Scenario, [int]$TimeoutSec = 120)
    TG17-Stop
    $playerLog = Join-Path $logRoot ("player_" + $Session + ".log")
    $probeLog = Join-Path $logRoot ("probe_" + $Session + ".log")
    if (Test-Path -LiteralPath $probeLog) { Remove-Item -LiteralPath $probeLog -Force -ErrorAction SilentlyContinue }
    if (-not (Test-Path -LiteralPath $logRoot)) { New-Item -ItemType Directory -Path $logRoot -Force | Out-Null }
    $p = Start-Process -FilePath $exe -ArgumentList @(
        '--tg17-session', $Session,
        '--tg17-scenario', $Scenario,
        '-logFile', $playerLog,
        '-screen-fullscreen', '0',
        '-screen-width', '1280',
        '-screen-height', '720'
    ) -PassThru
    try {
        $deadline = (Get-Date).AddSeconds($TimeoutSec)
        $result = $null
        while ((Get-Date) -lt $deadline) {
            if (Test-Path -LiteralPath $probeLog) {
                $content = Get-Content -LiteralPath $probeLog -Raw
                if ($content -match 'SCENARIO_PASS') { $result = 'PASS'; break }
                # Fatal failures only; ignore typewriter-induced advance-frame timeouts.
                $fatal = [regex]::Matches($content, 'SCENARIO_FAIL\s+([^\r\n]+)') |
                    ForEach-Object { $_.Groups[1].Value } |
                    Where-Object { $_ -notmatch 'WAIT_FAIL (advance-frame|advance-end-frame|graph-frame)' }
                if ($fatal -and $fatal.Count -gt 0) { $result = 'FAIL'; break }
            }
            Start-Sleep -Milliseconds 400
        }
        if ($result -eq $null) {
            "TIMEOUT session=$Session scenario=$Scenario"
            return $false
        }
        $detail = ($content -split "`n" | Where-Object { $_ -match 'SCENARIO_PASS|SCENARIO_FAIL|WAIT_FAIL' } | Select-Object -Last 2) -join ' | '
        "$result session=$Session scenario=$Scenario detail=$detail"
        return ($result -eq 'PASS')
    } finally {
        TG17-Stop
    }
}

"DRIVER_READY exe=$(Test-Path -LiteralPath $exe) saveRoot=$saveRoot"

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class TG14Win32 {
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT lpPoint);
    [DllImport("user32.dll")] public static extern bool SetActiveWindow(IntPtr hWnd);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
}
'@

$script:TG14Exe = '<TEST_ROOT>\Build\Windows\TGDev14Player.exe'
$script:TG14PlayerLogRoot = '<TEST_ROOT>\Logs'
$script:TG14ShotRoot = '<TEST_ROOT>\Screenshots'
$script:TG14SaveRoot = '<ISOLATED_PERSISTENT_ROOT>

function TG14-LogPath([string]$Session) { Join-Path $script:TG14PlayerLogRoot ("probe_" + $Session + ".log") }

function TG14-ClearSaves {
    foreach ($name in @('save_0.json','save_auto.json')) {
        $p = Join-Path $script:TG14SaveRoot $name
        if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue }
    }
}

function TG14-WaitScenario([string]$Session, [int]$Seconds = 90) {
    $path = TG14-LogPath $Session
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path -LiteralPath $path) {
            $line = Get-Content -LiteralPath $path | Where-Object { $_ -match 'SCENARIO_PASS|SCENARIO_FAIL' -and $_ -notmatch 'wait=keyboardText' } | Select-Object -Last 1
            if ($line) { return $line }
        }
        Start-Sleep -Milliseconds 250
    }
    return '<SCENARIO_TIMEOUT>'
}

function TG14-Proc([string]$Session) {
    $ci = Get-CimInstance Win32_Process | Where-Object {
        $_.Name -eq 'TGDev14Player.exe' -and $_.CommandLine -like "*--tg14-session $Session*"
    } | Select-Object -First 1
    if (-not $ci) { return $null }
    return (Get-Process -Id $ci.ProcessId -ErrorAction SilentlyContinue)
}

function TG14-FocusSession([string]$Session) {
    $p = TG14-Proc $Session
    if (-not $p) { throw "TG14-FocusSession: no process for $Session" }
    $h = $p.MainWindowHandle
    if ($h -eq [IntPtr]::Zero) { throw "TG14-FocusSession: no main window for $Session" }
    [TG14Win32]::ShowWindow($h, 9) | Out-Null
    [TG14Win32]::SetForegroundWindow($h) | Out-Null
    Start-Sleep -Milliseconds 250
    return $p
}

function TG14-ParseBounds([string]$Value) {
    $parts = $Value -split ','
    if ($parts.Count -ne 4) { throw "TG14-ParseBounds: invalid bounds $Value" }
    return @([int]$parts[0], [int]$parts[1], [int]$parts[2], [int]$parts[3])
}

function TG14-ButtonBounds([string]$Session, [string]$ButtonName) {
    $line = TG14-LastState $Session
    if ($line -notmatch ' bounds=') { return '' }
    $tail = ($line -split ' bounds=', 2)[1]
    $boundsPart = ($tail -split ' nameBounds=', 2)[0]
    foreach ($candidate in ($boundsPart -split ';')) {
        if ($candidate -match ('^' + [regex]::Escape($ButtonName) + '/.*/(-?\d+),(-?\d+),(-?\d+),(-?\d+)$')) {
            $rect = TG14-ParseBounds $matches[0].Substring($matches[0].LastIndexOf('/') + 1)
            if ($rect[2] -gt 0 -and $rect[3] -gt 0) { return ($rect -join ',') }
        }
    }
    return ''
}

function TG14-WaitButtonBounds([string]$Session, [string]$ButtonName, [int]$Seconds = 30) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        $value = TG14-ButtonBounds $Session $ButtonName
        if ($value) { return $value }
        Start-Sleep -Milliseconds 250
    }
    throw "TG14-WaitButtonBounds timeout: $ButtonName"
}

function TG14-ClickButton([string]$Session, [string]$ButtonName, [string]$WaitPattern = 'bounds=', [int]$Seconds = 40) {
    $null = TG14-FocusSession $Session
    $value = TG14-WaitButtonBounds $Session $ButtonName 60
    $rect = TG14-ParseBounds $value
    $x = $rect[0] + [int]($rect[2] / 2)
    $y = $rect[1] + [int]($rect[3] / 2)
    Write-Output ("CLICK_TARGET session={0} button={1} screenBounds={2} screen={3},{4}" -f $Session,$ButtonName,$value,$x,$y)
    TG14-Click $x $y
    if ($WaitPattern) { TG14-WaitState $Session $WaitPattern $Seconds }
}

function TG14-NameBounds([string]$Session) {
    $line = TG14-LastState $Session
    if ($line -match ' nameBounds=(-?\d+),(-?\d+),(-?\d+),(-?\d+)$') {
        $rect = TG14-ParseBounds $matches[0].Substring($matches[0].IndexOf('=') + 1)
        if ($rect[2] -gt 0 -and $rect[3] -gt 0) { return ($rect -join ',') }
    }
    return ''
}

function TG14-ClickNameField([string]$Session) {
    $null = TG14-FocusSession $Session
    $deadline = (Get-Date).AddSeconds(30)
    do {
        $value = TG14-NameBounds $Session
        if ($value) { break }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    if (-not $value) { throw 'TG14-ClickNameField: no valid name field bounds' }
    $rect = TG14-ParseBounds $value
    $x = $rect[0] + [int]($rect[2] / 2)
    $y = $rect[1] + [int]($rect[3] / 2)
    Write-Output ("CLICK_TARGET session={0} nameField screenBounds={1} screen={2},{3}" -f $Session,$value,$x,$y)
    TG14-Click $x $y
}

function TG14-Paste([string]$Text) {
    [System.Windows.Forms.Clipboard]::SetText($Text)
    [System.Windows.Forms.SendKeys]::SendWait('^v')
    Start-Sleep -Milliseconds 300
}

function TG14-Start([string]$Session = 'default', [string[]]$Extra = @()) {
    $playerLog = Join-Path $script:TG14PlayerLogRoot ("Player_" + $Session + ".log")
    $argList = @('--tg14-session', $Session, '-logFile', $playerLog, '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720') + $Extra
    $p = Start-Process -FilePath $script:TG14Exe -ArgumentList $argList -PassThru
    for ($i = 0; $i -lt 80; $i++) {
        $p.Refresh()
        if ($p.MainWindowHandle -ne [IntPtr]::Zero) { break }
        Start-Sleep -Milliseconds 250
    }
    if ($p.MainWindowHandle -eq [IntPtr]::Zero) { throw 'TG14-Start: no main window' }
    [TG14Win32]::ShowWindow($p.MainWindowHandle, 9) | Out-Null
    [TG14Win32]::SetWindowPos($p.MainWindowHandle, [IntPtr]::Zero, 80, 60, 0, 0, 0x0001) | Out-Null
    [TG14Win32]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
    Write-Output ("PID=" + $p.Id)
    return $p
}

function TG14-WaitState([string]$Session, [string]$Pattern, [int]$Seconds = 30) {
    $path = TG14-LogPath $Session
    $deadline = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-Path -LiteralPath $path) {
            $line = Get-Content -LiteralPath $path -Tail 80 | Where-Object { $_ -match ' STATE ' } | Select-Object -Last 1
            if ($line -and $line -match $Pattern) { return $line }
        }
        Start-Sleep -Milliseconds 250
    }
    throw ("TG14-WaitState timeout: " + $Pattern)
}

function TG14-LastState([string]$Session) {
    $path = TG14-LogPath $Session
    if (-not (Test-Path -LiteralPath $path)) { return '<no log>' }
    $line = Get-Content -LiteralPath $path -Tail 120 | Where-Object { $_ -match ' STATE ' } | Select-Object -Last 1
    if ($line) { return $line }
    return '<no state>'
}

function TG14-Click([int]$X, [int]$Y) {
    [TG14Win32]::SetCursorPos($X, $Y) | Out-Null
    Start-Sleep -Milliseconds 120
    [TG14Win32]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 80
    [TG14Win32]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 200
}

function TG14-Type([string]$Text) {
    [System.Windows.Forms.SendKeys]::SendWait($Text)
    Start-Sleep -Milliseconds 250
}

function TG14-Shot([string]$Name) {
    if (-not (Test-Path -LiteralPath $script:TG14ShotRoot)) { New-Item -ItemType Directory -Path $script:TG14ShotRoot | Out-Null }
    $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap($bounds.Width, $bounds.Height)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($bounds.X, $bounds.Y, 0, 0, $bmp.Size)
    $path = Join-Path $script:TG14ShotRoot ($Name + '.png')
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    Write-Output $path
}

function TG14-Saves {
    if (Test-Path -LiteralPath $script:TG14SaveRoot) {
        Get-ChildItem -LiteralPath $script:TG14SaveRoot -Force | ForEach-Object {
            "{0}`ttype={1}`tsize={2}`tlast={3:o}" -f $_.Name, $(if ($_.PSIsContainer) { 'dir' } else { 'file' }), $_.Length, $_.LastWriteTime
        }
    } else {
        '<persistent root missing>'
    }
}

function TG14-Clog([string]$Session, [int]$Tail = 40) {
    $path = TG14-LogPath $Session
    if (Test-Path -LiteralPath $path) { Get-Content -LiteralPath $path -Tail $Tail } else { '<no log>' }
}

function TG14-Stop([System.Diagnostics.Process]$Proc) {
    if ($Proc -and -not $Proc.HasExited) { Stop-Process -Id $Proc.Id -Force }
}

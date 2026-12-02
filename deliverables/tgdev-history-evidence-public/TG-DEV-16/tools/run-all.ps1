. '<TEST_ROOT>\tools\driver.ps1'

$ErrorActionPreference = 'Stop'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$results = @()
$results += "PROLOGUE_NEW " + (TG16-Run ("prologue_new-" + $stamp) 'prologue_new' 900)
$results += "CONTINUE_EXISTING " + (TG16-Run ("continue_existing-" + $stamp) 'continue_existing' 180)
$results += "CORRUPT " + (TG16-Run ("corrupt-" + $stamp) 'corrupt' 180)
$results += "KEEP_SLOT0 " + (TG16-Run ("keep_slot0-" + $stamp) 'keep_slot0' 240)
$results | ForEach-Object { Write-Output $_ }

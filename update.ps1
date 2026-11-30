# Playnite > Media > "Update my-console": installs the newest release (through a SYSTEM task, no admin prompt).
$log = 'C:\ProgramData\my-console\logs\update.log'
$seen = if (Test-Path $log) { @(Get-Content $log).Count } else { 0 }
Write-Host 'Checking for a new my-console release...' -ForegroundColor Cyan
schtasks /run /tn 'my-console Update' | Out-Null
Start-Sleep 3
do {
    Start-Sleep 1
    $lines = @(Get-Content $log -ErrorAction SilentlyContinue)
    if ($lines.Count -lt $seen) { $seen = 0 }
    $lines | Select-Object -Skip $seen | ForEach-Object { Write-Host $_ }
    $seen = $lines.Count
} while ((Get-ScheduledTask 'my-console Update').State -eq 'Running')
Start-Sleep 10

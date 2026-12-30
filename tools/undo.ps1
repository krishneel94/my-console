# Puts back what setup changed: registry values, scheduled tasks, firewall rules and its ProgramData folders. Run as admin.
# Apps stay installed (Settings > Apps), and the console account keeps its blank password.
param([string]$Data = 'C:\ProgramData\my-console')
$ErrorActionPreference = 'Stop'
$log = "$Data\undo.jsonl"
if (-not (Test-Path $log)) { throw "nothing recorded in $log" }
$entries = @(Get-Content $log | ForEach-Object { $_ | ConvertFrom-Json }); [array]::Reverse($entries)
$dirs = @(); $hives = @()
foreach ($e in $entries) {
    if ($e.task) { Stop-ScheduledTask $e.task -ErrorAction SilentlyContinue; Unregister-ScheduledTask $e.task -Confirm:$false -ErrorAction SilentlyContinue; continue }
    if ($e.fw) { Remove-NetFirewallRule -Name $e.fw -ErrorAction SilentlyContinue; continue }
    if ($e.dir) { $dirs += $e.dir; continue }
    if ($e.file) {
        if (Test-Path $e.backup) { Get-Process | Where-Object { $_.Path -like "$(Split-Path $e.file)\*" } | Stop-Process -Force; Start-Sleep 1; Copy-Item $e.backup $e.file -Force }
        continue
    }
    if ($e.reg -match '^Registry::HKEY_USERS\\(S-[\d-]+)' -and -not (Test-Path "Registry::HKEY_USERS\$($Matches[1])")) {
        $sid = $Matches[1]; $prof = (Get-CimInstance Win32_UserProfile -Filter "SID='$sid'").LocalPath
        & reg.exe load "HKU\$sid" "$prof\NTUSER.DAT" | Out-Null; $hives += $sid
    }
    if (-not (Test-Path $e.reg)) { continue }
    if ($null -eq $e.old) { Remove-ItemProperty $e.reg $e.name -ErrorAction SilentlyContinue }
    else { Set-ItemProperty $e.reg $e.name $(if ($e.type -eq 'Binary') { [byte[]]$e.old } else { $e.old }) -Type $e.type }
}
if ($hives) { [gc]::Collect(); foreach ($h in $hives) { & reg.exe unload "HKU\$h" | Out-Null } }
foreach ($d in $dirs + $Data | Select-Object -Unique) {
    Get-Process | Where-Object { $_.Path -like "$d\*" } | Stop-Process -Force
    Start-Sleep 1; Remove-Item $d -Recurse -Force -ErrorAction SilentlyContinue
}
if ((Get-Service wuauserv).StartType -eq 'Disabled') { Write-Host 'Windows Update is still off: Windows Update Blocker (Wub_x64.exe) > Enable turns it back on.' }
Write-Host 'Done. Restart to get the normal desktop back. Uninstall apps you no longer want in Settings > Apps.'

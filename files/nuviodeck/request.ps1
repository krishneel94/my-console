# Playnite > Media > "NuvioDeck Patch": asks the SYSTEM task to (re)patch NuvioDeck now, closing it if it is open.
$dir = 'C:\ProgramData\NuvioDeckPatch'
Set-Content "$dir\requests\force" '1'
$start = (Get-Item "$dir\patch.log" -ErrorAction SilentlyContinue).Length
schtasks /run /tn 'NuvioDeck Patch' | Out-Null
Write-Host "Patching NuvioDeck..."
for ($i = 0; $i -lt 60; $i++) { Start-Sleep 1; if ((Get-ScheduledTask 'NuvioDeck Patch').State -ne 'Running' -and $i -gt 2) { break } }
$text = Get-Content "$dir\patch.log" -Raw
if ($start) { $text = $text.Substring([Math]::Min($start, $text.Length)) }
Write-Host $text
Start-Sleep 8

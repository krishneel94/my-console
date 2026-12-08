# Hides every connected Sony / Nintendo pad from games with HidHide, so they only see DS4Windows' virtual Xbox pad.
# HidHide works on exact device IDs, and a pad gets a new ID when it is paired again, so setup runs this from a
# SYSTEM task at startup and whenever Windows sets up a new device. Other models: one VID or VID:PID per line in
# C:\ProgramData\my-console\hidhide.txt.
$cli = 'C:\Program Files\Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe'
if (-not (Test-Path $cli)) { return }
$list = 'C:\ProgramData\my-console\hidhide.txt'
$vids = if (Test-Path $list) { @(Get-Content $list | Where-Object { $_.Trim() }) } else { @('054C', '057E') }
$hidden = (& $cli --dev-list) -join "`n"
$present = @(Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object { ($_.InstanceId -split '\\')[0] -in 'HID', 'BTHENUM' })
foreach ($vp in $vids) {
    $vid, $prod = $vp.Trim() -split ':'
    foreach ($d in $present | Where-Object { $_.InstanceId -match "VID[_&](0002)?$vid" -and (-not $prod -or $_.InstanceId -match "PID[_&]$prod") }) {
        if ($hidden -notmatch [regex]::Escape($d.InstanceId)) { & $cli --dev-hide $d.InstanceId | Out-Null; "hid $($d.InstanceId)" }
    }
}
& $cli --cloak-on | Out-Null
# A PlayStation pad's own speaker (over USB, or through DS4Windows 5) shows up as a sound device, and Windows can
# switch the sound to the pad when it connects; keep it off so the sound stays on the TV. Its mic stays on.
Get-PnpDevice -Class AudioEndpoint -PresentOnly -ErrorAction SilentlyContinue |
    Where-Object { $_.FriendlyName -match 'DualSense|Wireless Controller' -and $_.InstanceId -like 'SWD\MMDEVAPI\{0.0.0.*' -and $_.Status -eq 'OK' } |
    ForEach-Object { Disable-PnpDevice -InstanceId $_.InstanceId -Confirm:$false; "sound off $($_.FriendlyName)" }

# Attaches Equalizer APO to the TV output when Windows has re-created that output under a new ID (after a driver update
# or an HDMI change). Does what DeviceSelector does for a pre-mix install, without its window. Runs as SYSTEM.
$ErrorActionPreference = 'Stop'
$eapo = '{EACD2258-FCAC-4FF4-B36D-419E924A6D79}'
$fx5 = '{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5'
$log = 'C:\ProgramData\AudioLab\eapo-attach.log'
if (-not (Test-Path 'C:\Program Files\EqualizerAPO\EqualizerAPO.dll')) { return }
$match = (Get-Content 'C:\ProgramData\AudioLab\output.txt' -ErrorAction SilentlyContinue) -join ''
if (-not $match) { return }
$render = 'SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render'
$fixed = @()
foreach ($k in Get-ChildItem "HKLM:\$render") {
    if ((Get-ItemProperty $k.PSPath).DeviceState -ne 1) { continue }
    $name = (Get-ItemProperty "$($k.PSPath)\Properties" -ErrorAction SilentlyContinue).'{a45c254e-df1c-4efd-8020-67d146a850e0},2'
    if ($name -notlike "*$match*") { continue }
    $fx = Get-ItemProperty "$($k.PSPath)\FxProperties" -ErrorAction SilentlyContinue
    if (-not $fx -or $fx.$fx5 -eq $eapo) { continue }
    # what DeviceSelector saves: the original effects, which Equalizer APO loads as its children
    $child = New-Item "HKLM:\SOFTWARE\EqualizerAPO\Child APOs\$($k.PSChildName)" -Force
    foreach ($i in 1, 2, 5, 6, 7) {
        $n = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},$i"
        $child.SetValue($n, $(if ($fx.$n) { $fx.$n } else { '!VALUE' }))
    }
    $child.SetValue('PreMixChild', "$($fx.$fx5)"); $child.SetValue('PostMixChild', '')
    $child.SetValue('AllowSilentBufferModification', 'false'); $child.SetValue('Version', '2')
    # administrators may only set values on this key, so open it for exactly that
    $w = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey("$render\$($k.PSChildName)\FxProperties", 'ReadWriteSubTree', 'SetValue, QueryValues')
    $w.SetValue($fx5, $eapo); $w.Close()
    $fixed += "$name $($k.PSChildName)"
}
if ($fixed) {
    Restart-Service audiosrv -Force
    Add-Content $log "$(Get-Date -Format s) attached to $($fixed -join ', ')"
    "attached to $($fixed -join ', ')"
}

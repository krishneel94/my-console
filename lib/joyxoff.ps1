# JoyXoff profiles as text. A .joyx file (JoyXoff -export / -import) is a 10-byte header, 100 bindings of 32 bytes
# (25 buttons x 4 sets: primary, secondary "mod+", alt-1, alt-2) and 116 bytes of profile settings. A binding is
# u16 action, u16 kind, 20 bytes of parameters, a press mode byte (0 hold, 1 repeat, 2 tap) and padding.
Add-Type -AssemblyName System.Windows.Forms

$JxButtons = 'Back', 'Start', 'A', 'B', 'X', 'Y', 'LB', 'RB', 'LT', 'RT', 'Left', 'Right', 'Down', 'Up', 'L3', 'R3',
    'LS.Left', 'LS.Right', 'LS.Down', 'LS.Up', 'RS.Left', 'RS.Right', 'RS.Down', 'RS.Up', 'Guide'
$JxSets = '', 'mod+', 'alt1+', 'alt2+'
# Fixed actions, as action/kind/parameters hex.
$JxNamed = [ordered]@{
    'nothing'          = '35000100'
    'click'            = '0700020001'
    'middle click'     = '08000200000001'
    'right click'      = '090002000000000001'
    'pointer left'     = '0e000300ffff'
    'pointer right'    = '0f00030001'
    'pointer down'     = '100003000000ffff'
    'pointer up'       = '11000300000001'
    'scroll left'      = '0a00050001'
    'scroll right'     = '0b000500ffff'
    'scroll down'      = '0c000400ffff'
    'scroll up'        = '0d00040001'
    'turn off controller' = '3000060005'
    'toggle bindings'  = '3100060006'
    'show keyboard'    = '3200060007'
    'close keyboard'   = '670006000f'
    'modifier'         = '470006000c'
}
$JxModes = @{ 1 = ' (repeat)'; 2 = ' (tap)' }
$JxEmpty = [byte[]](0x35, 0, 1, 0) + (New-Object byte[] 28)   # what JoyXoff stores for an unassigned slot

# Bytes as hex without trailing zero bytes.
function JxHex([byte[]]$B) { $h = -join ($B | ForEach-Object { $_.ToString('x2') }); while ($h.EndsWith('00')) { $h = $h.Substring(0, $h.Length - 2) }; $h }
foreach ($k in @($JxNamed.Keys)) { while ($JxNamed[$k].EndsWith('00')) { $JxNamed[$k] = $JxNamed[$k].Substring(0, $JxNamed[$k].Length - 2) } }

function ConvertFrom-JxBinding([byte[]]$R) {
    $mode = $JxModes[[int]$R[24]]
    $act = [BitConverter]::ToUInt16($R, 0); $kind = [BitConverter]::ToUInt16($R, 2)
    $p = $R[4..23]; $hex = JxHex $R[0..23]
    foreach ($n in $JxNamed.Keys) { if ($hex -eq $JxNamed[$n]) { return "$n$mode" } }
    $vk = { param($v) [string][Windows.Forms.Keys]$v }
    if ($kind -eq 1 -and $act -ne 0x27 -and $act -ne 0x35 -and $p[1] -eq 0 -and -not ($p[2..19] | Where-Object { $_ })) { return "key $(& $vk $p[0])$(if ($act -ne 1) { " /$act" })$mode" }
    if ($kind -eq 1 -and $act -eq 0x27) {
        $keys = for ($i = 0; $i -lt 20 -and $p[$i]; $i += 2) { & $vk $p[$i] }
        return "keys $($keys -join ' ')$mode"
    }
    "raw $hex$(if ($R[24]) { " mode $($R[24])" })"
}

function ConvertTo-JxBinding([string]$Text) {
    $r = New-Object byte[] 32
    if ($Text -match '^(.*?)\s*\((repeat|tap)\)$') { $Text = $Matches[1]; $r[24] = if ($Matches[2] -eq 'repeat') { 1 } else { 2 } }
    $bytes = { param($h) for ($i = 0; $i -lt $h.Length; $i += 2) { [Convert]::ToByte($h.Substring($i, 2), 16) } }
    $vk = { param($n) [int][Windows.Forms.Keys]$n }
    if ($JxNamed.Contains($Text)) { $b = & $bytes $JxNamed[$Text]; [Array]::Copy([byte[]]$b, $r, $b.Count) }
    elseif ($Text -match '^key (\w+)(?: /(\d+))?$') {
        $r[0] = if ($Matches[2]) { [int]$Matches[2] } else { 1 }; $r[2] = 1; $r[4] = & $vk $Matches[1]
    }
    elseif ($Text -match '^keys (.+)$') {
        $r[0] = 0x27; $r[2] = 1; $i = 4
        foreach ($k in $Matches[1] -split ' ') { $r[$i] = & $vk $k; $i += 2 }
    }
    elseif ($Text -match '^raw ([0-9a-f]+)(?: mode (\d))?$') {
        $b = [byte[]](& $bytes $Matches[1]); [Array]::Copy($b, $r, $b.Count); if ($Matches[2]) { $r[24] = [int]$Matches[2] }
    }
    else { throw "unknown JoyXoff action: $Text" }
    $r
}

# .joyx bytes -> text lines: "target desktop|keyboard|process" (process profiles also have "path" and "name" lines,
# which setup reads), one line per assigned binding, and the settings.
function ConvertFrom-Joyx([byte[]]$Bytes, [string]$Target) {
    "target $Target"
    for ($i = 0; $i -lt 100; $i++) {
        $r = [byte[]]$Bytes[(10 + $i * 32)..(41 + $i * 32)]
        if ((JxHex $r) -eq (JxHex $JxEmpty)) { continue }
        $line = ConvertFrom-JxBinding $r
        "$($JxSets[$i % 4])$($JxButtons[[math]::Floor($i / 4)]) = $line"
    }
    "settings $(-join ($Bytes[3210..($Bytes.Count - 1)] | ForEach-Object { $_.ToString('x2') }))"
}

# Text lines -> .joyx bytes. Bindings not listed are empty.
function ConvertTo-Joyx([string[]]$Lines) {
    $b = New-Object byte[] 3326
    for ($i = 0; $i -lt 100; $i++) { $JxEmpty.CopyTo($b, 10 + $i * 32) }
    $kind = 'dpb'
    foreach ($l in $Lines | ForEach-Object { $_.Trim() } | Where-Object { $_ -and -not $_.StartsWith('#') }) {
        if ($l -match '^target (\S+)') { if ($Matches[1] -eq 'keyboard') { $kind = 'vkb' }; continue }
        if ($l -match '^(path|name) ') { continue }
        if ($l -match '^settings ([0-9a-f]+)$') {
            $h = $Matches[1]; for ($i = 0; $i -lt $h.Length; $i += 2) { $b[3210 + $i / 2] = [Convert]::ToByte($h.Substring($i, 2), 16) }; continue
        }
        if ($l -notmatch '^((?:mod|alt1|alt2)\+)?([\w.]+)\s*=\s*(.+)$') { throw "bad JoyXoff line: $l" }
        $set = [array]::IndexOf($JxSets, "$($Matches[1])"); $btn = [array]::IndexOf($JxButtons, $Matches[2])
        if ($btn -lt 0) { throw "unknown button in: $l" }
        [Array]::Copy((ConvertTo-JxBinding $Matches[3]), 0, $b, 10 + ($btn * 4 + $set) * 32, 32)
    }
    [Text.Encoding]::ASCII.GetBytes("JBD09`0$kind`0").CopyTo($b, 0)
    $b
}

# JoyXoff reads its profiles when it starts: restart its window as whoever ran it, the way it was started.
function Restart-JoyXoff {
    $exe = "${env:ProgramFiles(x86)}\Joyxoff\Joyxoff.exe"
    $p = Get-CimInstance Win32_Process -Filter "Name='Joyxoff.exe'" | Where-Object ExecutablePath -eq $exe | Select-Object -First 1
    $user = (Get-CimInstance Win32_ComputerSystem).UserName   # whoever is signed in at the TV
    if (-not ($p -and $user)) { return }
    $arguments = $p.CommandLine -replace '^\s*("[^"]*"|\S+)\s*'
    Stop-Process -Id $p.ProcessId -Force; Start-Sleep 1
    $act = if ($arguments) { New-ScheduledTaskAction -Execute $exe -Argument $arguments } else { New-ScheduledTaskAction -Execute $exe }
    # not as the old copy's owner: once a SYSTEM copy existed, it stayed in session 0, where its keys and mouse reach no app
    $who = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest
    Register-ScheduledTask 'JoyXoff restart' -Action $act -Principal $who -Force | Out-Null
    Start-ScheduledTask 'JoyXoff restart'; Start-Sleep 3; Unregister-ScheduledTask 'JoyXoff restart' -Confirm:$false
}

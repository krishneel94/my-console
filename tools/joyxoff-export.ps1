# Writes this PC's JoyXoff profiles as text (the format setup imports), so changes made in JoyXoff's window can go
# into git. Run it in an admin PowerShell:  tools\joyxoff-export.ps1 [-Out files\joyxoff]
# Personal profiles (a game on your own drive) belong in private\joyxoff instead of the public folder.
param([string]$Out = "$PSScriptRoot\..\files\joyxoff")
. "$PSScriptRoot\..\lib\joyxoff.ps1"
$exe = "${env:ProgramFiles(x86)}\Joyxoff\Joyxoff.exe"
$tmp = "$env:TEMP\joyx-export"; Remove-Item $tmp -Recurse -ErrorAction SilentlyContinue; New-Item -ItemType Directory $tmp | Out-Null
$export = { param($dest, $sel) Start-Process $exe -ArgumentList "-export -destpath `"$dest`" $sel" -Wait; [IO.File]::ReadAllBytes($dest) }
New-Item -ItemType Directory $Out -Force | Out-Null

ConvertFrom-Joyx (& $export "$tmp\d.joyx" '-desktop') desktop | Set-Content "$Out\desktop.txt"
ConvertFrom-Joyx (& $export "$tmp\k.joyx" '-vk') keyboard | Set-Content "$Out\keyboard.txt"

# Process profiles: bindings.bin holds each one's 3200 bytes of bindings, then a 20-byte header, its path and its name.
$bin = [IO.File]::ReadAllBytes("$env:ProgramData\Joyxoff\bindings.bin")
for ($i = 0; $i -lt [BitConverter]::ToUInt32($bin, 6); $i++) {
    $o = 10 + $i * 4356 + 3200
    $path = [Text.Encoding]::Unicode.GetString($bin, $o + 20, 520).Split([char]0)[0]
    $name = [Text.Encoding]::Unicode.GetString($bin, $o + 540, 520).Split([char]0)[0]
    $text = ConvertFrom-Joyx (& $export "$tmp\$i.joyx" "-procpath `"$path`"") process
    $file = ($name -replace '[^\w-]+', '-').Trim('-').ToLower()
    @($text[0], "path $($path.Replace($env:APPDATA, '%APPDATA%').Replace($env:LOCALAPPDATA, '%LOCALAPPDATA%'))", "name $name") + $text[1..($text.Count - 1)] |
        Set-Content "$Out\$file.txt"
    "$file.txt  $path"
}
Remove-Item $tmp -Recurse

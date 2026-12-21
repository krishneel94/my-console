# JoyXoff profiles, after the apps they are for are installed.
$jxExe = "${env:ProgramFiles(x86)}\Joyxoff\Joyxoff.exe"

# Profiles live as text in files\joyxoff (and private\joyxoff, which wins on the same name); JoyXoff's own command line
# exports what it has and imports the ones that differ.
Step 'JoyXoff profiles' {
    if (-not ($Cfg.joyxoff -and (Test-Path $jxExe))) { Skip 'JoyXoff is off or not installed'; return }
    . "$Root\lib\joyxoff.ps1"
    $imported = $false
    $profiles = @{}; foreach ($d in "$Root\files\joyxoff", "$Data\joyxoff") { Get-ChildItem "$d\*.txt" -ErrorAction SilentlyContinue | ForEach-Object { $profiles[$_.Name] = @(Get-Content $_.FullName) } }
    # Media tiles marked "pad": true read the controller themselves, so their app gets JoyXoff's keyboard and guide button only
    $padApp = @(Get-Content "$Root\files\joyxoff\reads-pad.profile")
    foreach ($list in "$Root\files\playnite\ConsoleMedia\entries.json", "$Data\media.json") {
        if (Test-Path $list) { foreach ($e in (Get-Content $list -Raw | ConvertFrom-Json) | Where-Object pad) { $profiles["tile $($e.name)"] = @('target process', "path $($e.path)", "name $($e.name)") + $padApp } }
    }
    if ($Cfg.video_links) { $profiles['mpv'] = @('target process', 'path C:\ProgramData\mpv\mpv.exe', 'name mpv') + $padApp }   # video links read the pad
    $tmp = "$env:TEMP\my-console-joyx"; New-Item -ItemType Directory $tmp -Force | Out-Null
    $jx = { param([string[]]$a) Start-Process $jxExe -ArgumentList $a -Wait -WindowStyle Hidden }
    foreach ($name in $profiles.Keys | Sort-Object) {
        $lines = $profiles[$name]
        $field = { param($n) foreach ($l in $lines) { if ($l -match "^$n (.+)") { return $Matches[1] } }; '' }
        $path = [Environment]::ExpandEnvironmentVariables((& $field path).Replace('%APPDATA%', $Roaming).Replace('%LOCALAPPDATA%', $Local))
        $sel = switch (& $field target) { 'desktop' { '-desktop' } 'keyboard' { '-vk' } default { "-procpath `"$path`"" } }
        if ($path -and -not (Test-Path $path)) { continue }   # the app isn't installed
        $want = ConvertTo-Joyx $lines; $have = "$tmp\have.joyx"; Remove-Item $have -ErrorAction SilentlyContinue
        & $jx "-export -destpath `"$have`" $sel"
        if (-not (Test-Path $have)) { & $jx "-add $sel -procname `"$(& $field name)`"" }
        elseif ([Convert]::ToBase64String([IO.File]::ReadAllBytes($have)[10..3209]) -eq [Convert]::ToBase64String($want[10..3209])) { continue }
        [IO.File]::WriteAllBytes("$tmp\want.joyx", $want)
        & $jx "-import -srcpath `"$tmp\want.joyx`" $sel"
        $name; Changed; $imported = $true
    }
    Remove-Item $tmp -Recurse -ErrorAction SilentlyContinue
    if ($imported) { Restart-JoyXoff }
}

# Games get an empty profile the first time Playnite starts them (files\playnite\GameControls asks this task).
Step 'JoyXoff stays out of games' {
    if (-not ($Cfg.joyxoff -and (Test-Path $jxExe))) { Skip 'JoyXoff is off or not installed'; return }
    $d = 'C:\ProgramData\GameControls'
    Copy-Changed "$Root\files\gamecontrols" $d
    Copy-Changed "$Root\lib\joyxoff.ps1" "$d\joyxoff.ps1"
    Protect-Dir $d
    New-Item -ItemType Directory "$d\requests" -Force | Out-Null
    & icacls "$d\requests" /grant '*S-1-5-32-545:(OI)(CI)M' /C /Q | Out-Null
    Set-SystemTask 'JoyXoff Game Profiles' "$d\add-profiles.ps1"
}

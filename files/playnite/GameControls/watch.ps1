# Waits up to ten minutes for the game's window (big games can take several to open one) (a program inside one of the |-separated folders) and asks the
# "JoyXoff Game Profiles" task to give that program an empty profile.
param([string]$Dirs)
$roots = $Dirs.Split('|') | ForEach-Object { $_.TrimEnd('\') + '\' }
$inGame = { param($p) $p.Path -and ($roots | Where-Object { $p.Path.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) }) }
for ($i = 0; $i -lt 300; $i++) {
    Start-Sleep 2
    $game = Get-Process | Where-Object { $_.MainWindowHandle -ne 0 -and (& $inGame $_) } | Select-Object -First 1
    if ($game) {
        Set-Content "C:\ProgramData\GameControls\requests\$([Guid]::NewGuid()).txt" $game.Path
        schtasks /run /tn 'JoyXoff Game Profiles' | Out-Null
        return
    }
}
Add-Content "$env:TEMP\GameControls.log" "$(Get-Date -Format s) no window from $Dirs within ten minutes"

# Waits for the game's window (a program inside one of the |-separated folders) and asks the "JoyXoff Game Profiles"
# task to give that program an empty profile. Keeps waiting while the game's programs run, however long it takes to
# open a window; gives up once none has run for two minutes.
param([string]$Dirs)
$roots = $Dirs.Split('|') | ForEach-Object { $_.TrimEnd('\') + '\' }
$inGame = { param($p) $p.Path -and ($roots | Where-Object { $p.Path.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) }) }
$seen = Get-Date
while (((Get-Date) - $seen).TotalMinutes -lt 2) {
    Start-Sleep 2
    $procs = @(Get-Process | Where-Object { & $inGame $_ })
    if ($procs) { $seen = Get-Date }
    $game = $procs | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
    if ($game) {
        Set-Content "C:\ProgramData\GameControls\requests\$([Guid]::NewGuid()).txt" $game.Path
        schtasks /run /tn 'JoyXoff Game Profiles' | Out-Null
        return
    }
}
Add-Content "$env:TEMP\GameControls.log" "$(Get-Date -Format s) no window from $Dirs"

# The first time a game runs, asks for an empty JoyXoff profile for it (C:\ProgramData\GameControls), so the sticks
# only drive the game. Media tiles keep their app's controls.
function OnGameStarted($evnArgs)
{
    $game = $evnArgs.Game
    if ($game.CategoryIds -and $game.CategoryIds.Contains([Guid]'eb893120-d2ad-495c-beb2-3b419263cb4d')) { return }   # Media
    if (-not (Test-Path 'C:\ProgramData\GameControls\requests')) { return }
    # the game's window belongs to a program in its install folder, or in its emulator's
    $dirs = @($game.InstallDirectory)
    foreach ($a in $game.GameActions | Where-Object { $_.IsPlayAction -and $_.Type -eq [Playnite.SDK.Models.GameActionType]::Emulator }) {
        $emu = $PlayniteApi.Database.Emulators.Get($a.EmulatorId); if ($emu) { $dirs += $emu.InstallDir }
    }
    $dirs = @($dirs | Where-Object { $_ } | ForEach-Object { $PlayniteApi.ExpandGameVariables($game, $_) })
    if (-not $dirs) { return }
    $watch = Join-Path $env:APPDATA 'Playnite\Extensions\GameControls\watch.ps1'
    $__logger.Info("GameControls: watching for '$($game.Name)' in $($dirs -join ', ')")
    Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$watch`"", "`"$($dirs -join '|')`""
}

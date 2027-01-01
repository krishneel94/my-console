# The first time a game runs, asks for an empty JoyXoff profile for it (C:\ProgramData\GameControls), so the sticks
# only drive the game. Media and Utilities tiles keep their app's controls. It also notes which game runs, for the
# local AI (files\apps\LocalAI.cs).
function OnGameStarted($evnArgs)
{
    $game = $evnArgs.Game
    if ($game.CategoryIds -and ($game.CategoryIds.Contains([Guid]'eb893120-d2ad-495c-beb2-3b419263cb4d') -or $game.CategoryIds.Contains([Guid]'5f0c2a71-3d6e-4b8a-9c1f-7a2e8d4b6c90'))) { return }   # Media, Utilities
    # the game's window belongs to a program in its install folder, or in its emulator's
    $dirs = @($game.InstallDirectory)
    foreach ($a in $game.GameActions | Where-Object { $_.IsPlayAction -and $_.Type -eq [Playnite.SDK.Models.GameActionType]::Emulator }) {
        $emu = $PlayniteApi.Database.Emulators.Get($a.EmulatorId); if ($emu) { $dirs += $emu.InstallDir }
    }
    $dirs = @($dirs | Where-Object { $_ } | ForEach-Object { $PlayniteApi.ExpandGameVariables($game, $_) })
    if (-not $dirs) { return }
    $playing = Join-Path $env:LOCALAPPDATA 'my-console\playing.txt'   # the local AI leaves the graphics card alone while these run
    New-Item -ItemType Directory (Split-Path $playing) -Force | Out-Null; Set-Content $playing $dirs
    if (-not (Test-Path 'C:\ProgramData\GameControls\requests')) { return }
    $watch = Join-Path $env:APPDATA 'Playnite\Extensions\GameControls\watch.ps1'
    $__logger.Info("GameControls: watching for '$($game.Name)' in $($dirs -join ', ')")
    Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$watch`"", "`"$($dirs -join '|')`""
}

function OnGameStopped($evnArgs)
{
    Remove-Item (Join-Path $env:LOCALAPPDATA 'my-console\playing.txt') -ErrorAction SilentlyContinue
}

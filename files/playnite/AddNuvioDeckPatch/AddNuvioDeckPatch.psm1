function OnApplicationStarted()
{
    $name  = 'NuvioDeck Patch'
    $exe   = 'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe'
    $media = Join-Path $env:APPDATA 'Playnite\Extensions\AddNuvioDeckPatch\media'
    $db    = $PlayniteApi.Database
    if (-not (Test-Path $exe)) { $__logger.Warn("AddNuvioDeckPatch: PowerShell missing at $exe"); return }

    $game = $db.Games | Where-Object { $_.Name -eq $name } | Select-Object -First 1
    $isNew = -not $game
    if ($isNew) {
        $game = New-Object 'Playnite.SDK.Models.Game' $name
        $game.IsInstalled = $true
        $game.InstallDirectory = 'C:\ProgramData\NuvioDeckPatch'
        $action = New-Object 'Playnite.SDK.Models.GameAction'
        $action.Name = 'Open'
        $action.Type = [Playnite.SDK.Models.GameActionType]::File
        $action.Path = $exe
        $action.Arguments = '-NoProfile -ExecutionPolicy Bypass -File C:\ProgramData\NuvioDeckPatch\request.ps1'
        $action.WorkingDir = 'C:\ProgramData\NuvioDeckPatch'
        $action.IsPlayAction = $true
        $game.GameActions = New-Object 'System.Collections.ObjectModel.ObservableCollection[Playnite.SDK.Models.GameAction]'
        $game.GameActions.Add($action)
        $game.Description = 'Re-applies the PlayStation glyphs and controller fixes after a NuvioDeck update.'
    }
    $changed = $false
    $mediaCat = [Guid]'eb893120-d2ad-495c-beb2-3b419263cb4d'
    if (-not $game.CategoryIds) { $game.CategoryIds = New-Object 'System.Collections.Generic.List[Guid]' }
    if (-not $game.CategoryIds.Contains($mediaCat)) { $game.CategoryIds.Add($mediaCat); $changed = $true }

    foreach ($pair in @(@('CoverImage', 'cover.png'), @('BackgroundImage', 'background.png'), @('Icon', 'icon.png'))) {
        $file = Join-Path $media $pair[1]
        if ((Test-Path $file) -and [string]::IsNullOrEmpty($game.($pair[0]))) { $game.($pair[0]) = $db.AddFile($file, $game.Id); $changed = $true }
    }
    if ($isNew) { $db.Games.Add($game); $__logger.Info("AddNuvioDeckPatch: added '$name'") }
    elseif ($changed) { $db.Games.Update($game); $__logger.Info("AddNuvioDeckPatch: updated '$name'") }

    $logoDir = Join-Path $PlayniteApi.Paths.ConfigurationPath "ExtraMetadata\games\$($game.Id)"
    if (-not (Test-Path "$logoDir\Logo.png") -and (Test-Path "$media\Logo.png")) {
        New-Item -ItemType Directory -Force $logoDir | Out-Null; Copy-Item "$media\Logo.png" "$logoDir\Logo.png"
    }
}

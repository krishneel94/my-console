function OnApplicationStarted()
{
    $gbVersion = '2026-11-29.2'
    $extDir = $PSScriptRoot
    $mediaDir = Join-Path $extDir 'media'
    $stateFile = Join-Path $extDir 'applied.json'
    try {
        if (Test-Path $stateFile) {
            $stateObj = Get-Content -Raw $stateFile | ConvertFrom-Json
            if ($stateObj.version -eq $gbVersion) {
                $__logger.Info("GameBackgrounds: version $($gbVersion) already applied")
                return
            }
        }
        $okCount = 0
        foreach ($mf in Get-ChildItem $mediaDir -File | Where-Object { $_.Extension -in '.jpg', '.png' }) {
            $gid = [guid]::Empty
            if (-not [guid]::TryParse($mf.BaseName, [ref]$gid)) { continue }
            $game = $PlayniteApi.Database.Games.Get($gid)
            if ($null -eq $game) { $__logger.Warn("GameBackgrounds: game $gid not found"); continue }
            $oldBg = $game.BackgroundImage
            $newBg = $PlayniteApi.Database.AddFile($mf.FullName, $game.Id)
            $game.BackgroundImage = $newBg
            $PlayniteApi.Database.Games.Update($game)
            if ($oldBg -and $oldBg -notmatch '^https?://' -and $oldBg -ne $game.CoverImage -and $oldBg -ne $newBg) {
                try { $PlayniteApi.Database.RemoveFile($oldBg) } catch { $__logger.Warn("GameBackgrounds: could not remove $oldBg : $_") }
            }
            $__logger.Info("GameBackgrounds: $($game.Name) -> $newBg")
            $okCount++
        }
        $stateJson = [pscustomobject]@{ version = $gbVersion; applied = (Get-Date).ToString('s'); count = $okCount } | ConvertTo-Json
        [IO.File]::WriteAllText($stateFile, $stateJson, (New-Object Text.UTF8Encoding $false))
        $__logger.Info("GameBackgrounds: applied version $($gbVersion) to $okCount games")
    }
    catch {
        $__logger.Error("GameBackgrounds: failed: $_")
    }
}

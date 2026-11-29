# Applies art (cover, icon, background, logo) to the Media entries by name.
# Art lives in media\<safe name>\; bump that folder's art.txt to replace the art.
function OnApplicationStarted()
{
    $names = 'Kodi', 'IPTV', 'Streamed.pk', 'Youtube', '67 Movies', 'Stremio', 'StreamSports99'
    $root = Join-Path $env:APPDATA 'Playnite\Extensions\MediaArt\media'
    $db = $PlayniteApi.Database
    foreach ($name in $names) {
        try {
            $media = Join-Path $root ($name -replace '[^A-Za-z0-9._-]', '_')
            $ver = (Get-Content (Join-Path $media 'art.txt') -EA SilentlyContinue) -join ''
            if (-not $ver) { continue }
            $game = $db.Games | Where-Object { $_.Name -eq $name } | Select-Object -First 1
            if (-not $game) { continue }
            $replace = $game.Notes -ne "art:$ver"
            $changed = $false
            foreach ($pair in @(@('CoverImage', 'cover.png'), @('BackgroundImage', 'background.png'), @('Icon', 'icon.png'))) {
                $file = Join-Path $media $pair[1]
                if (-not (Test-Path $file)) { continue }
                if ($replace -or [string]::IsNullOrEmpty($game.($pair[0]))) {
                    if (-not [string]::IsNullOrEmpty($game.($pair[0]))) { $db.RemoveFile($game.($pair[0])) }
                    $game.($pair[0]) = $db.AddFile($file, $game.Id); $changed = $true
                }
            }
            $logo = Join-Path $media 'Logo.png'
            $dest = Join-Path $PlayniteApi.Paths.ConfigurationPath "ExtraMetadata\games\$($game.Id)\Logo.png"
            if ((Test-Path $logo) -and ($replace -or -not (Test-Path $dest))) {
                New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
                Copy-Item $logo $dest -Force
                $__logger.Info("MediaArt: logo copied for '$name'")
            }
            if ($replace) { $game.Notes = "art:$ver"; $changed = $true }
            if ($changed) { $db.Games.Update($game); $__logger.Info("MediaArt: updated '$name' (art:$ver)") }
        } catch {
            $__logger.Error("MediaArt: '$name' failed: $($_.Exception.Message)")
        }
    }
}

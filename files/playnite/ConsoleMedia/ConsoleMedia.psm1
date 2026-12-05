# Media and Utilities rows for the console: adds the tiles in entries.json (and C:\ProgramData\my-console\media.json, your own, which
# wins on the same name) when the app is installed, keeps their launch command as listed, puts them in the Media category / filter preset
# (or Utilities, for an entry with "row": "Utilities")
# (an entry's "sort" is its sorting name, so "01" puts it first), and applies art from media\<name>\
# (or C:\ProgramData\my-console\assets\media\<name>\) to any game with that name. Bump art.txt to replace art.
# Tiles track only the process they start: a browser can leave other processes behind that keep a tile "running".
function OnApplicationStarted()
{
    $db = $PlayniteApi.Database
    $here = Join-Path $env:APPDATA 'Playnite\Extensions\ConsoleMedia'
    $artDirs = @((Join-Path $here 'media'), 'C:\ProgramData\my-console\assets\media')
    $safe = { param($n) $n -replace '[^A-Za-z0-9._-]', '_' }
    try {
        # each row is a category with its own filter preset (what the theme shows as a row); tiles pick one with "row"
        $rowFor = @{}
        foreach ($r in @(@('Media', 'eb893120-d2ad-495c-beb2-3b419263cb4d'), @('Utilities', '5f0c2a71-3d6e-4b8a-9c1f-7a2e8d4b6c90'))) {
            $c = $db.Categories | Where-Object { $_.Name -eq $r[0] } | Select-Object -First 1
            if (-not $c) { $c = New-Object 'Playnite.SDK.Models.Category' $r[0]; $c.Id = [Guid]$r[1]; $db.Categories.Add($c) }
            if (-not ($db.FilterPresets | Where-Object { $_.Name -eq $r[0] })) {
                try {
                    $p = New-Object 'Playnite.SDK.Models.FilterPreset'; $p.Name = $r[0]; $p.ShowInFullscreeQuickSelection = $true
                    $p.Settings = New-Object 'Playnite.SDK.Models.FilterPresetSettings'
                    $p.Settings.Category = [Playnite.SDK.Models.IdItemFilterItemProperties]::new($c.Id)
                    $db.FilterPresets.Add($p)
                } catch { $__logger.Warn("ConsoleMedia: no $($r[0]) filter preset: $($_.Exception.Message)") }
            }
            $rowFor[$r[0]] = $c
        }

        # Playnite's own Favorites row goes after the console's rows. Moved, never hidden: Playnite keeps the last row's filter.
        try {
            $fav = $db.FilterPresets | Where-Object { $_.Name -eq 'Favorites' } | Select-Object -First 1
            $set = $db.FilterPresets.GetSettings(); $ids = @($db.FilterPresets | ForEach-Object { $_.Id })
            $order = @(@($set.SortingOrder) + $ids | Where-Object { $ids -contains $_ } | Select-Object -Unique)
            if ($fav -and $order[-1] -ne $fav.Id) {
                $set.SortingOrder = [Collections.Generic.List[Guid]]@(@($order | Where-Object { $_ -ne $fav.Id }) + $fav.Id)
                $db.FilterPresets.SetSettings($set)
            }
        } catch { $__logger.Warn("ConsoleMedia: row order unchanged: $($_.Exception.Message)") }

        # a Games row for everything else (no category, or any other than the console's): Selene shows the rows as tabs
        if (-not ($db.FilterPresets | Where-Object { $_.Name -eq 'Games' })) {
            try {
                $ids = [Collections.Generic.List[Guid]]@(@([Guid]::Empty) + @($db.Categories | Where-Object { $rowFor.Values.Id -notcontains $_.Id } | ForEach-Object { $_.Id }))
                $p = New-Object 'Playnite.SDK.Models.FilterPreset'; $p.Name = 'Games'; $p.ShowInFullscreeQuickSelection = $true
                $p.Settings = New-Object 'Playnite.SDK.Models.FilterPresetSettings'
                $p.Settings.Category = [Playnite.SDK.Models.IdItemFilterItemProperties]::new($ids)
                $db.FilterPresets.Add($p)
            } catch { $__logger.Warn("ConsoleMedia: no Games filter preset: $($_.Exception.Message)") }
        }

        $byName = [ordered]@{}
        foreach ($e in (Get-Content (Join-Path $here 'entries.json') -Raw | ConvertFrom-Json)) { $byName[$e.name] = $e }
        if (Test-Path 'C:\ProgramData\my-console\media.json') { foreach ($e in (Get-Content 'C:\ProgramData\my-console\media.json' -Raw | ConvertFrom-Json)) { $byName[$e.name] = $e } }
        foreach ($e in $byName.Values) {
            $cat = $rowFor[$(if ($e.row) { $e.row } else { 'Media' })]; $other = @($rowFor.Values | Where-Object { $_.Id -ne $cat.Id })
            $exe = [Environment]::ExpandEnvironmentVariables($e.path)
            $args_ = if ($e.args) { [Environment]::ExpandEnvironmentVariables($e.args) } else { '' }
            $need = if ($e.requires) { [Environment]::ExpandEnvironmentVariables($e.requires) } else { $exe }
            if (-not (Test-Path $need)) { continue }
            $game = $db.Games | Where-Object { $_.Name -eq $e.name } | Select-Object -First 1
            if (-not $game) {
                $game = New-Object 'Playnite.SDK.Models.Game' $e.name
                $game.IsInstalled = $true; $game.InstallDirectory = Split-Path $exe; $game.Description = $e.description
                if ($e.sort) { $game.SortingName = $e.sort }
                $a = New-Object 'Playnite.SDK.Models.GameAction'
                $a.Name = 'Open'; $a.Type = [Playnite.SDK.Models.GameActionType]::File; $a.IsPlayAction = $true
                $a.Path = $exe; $a.Arguments = $args_; $a.WorkingDir = Split-Path $exe
                $a.TrackingMode = [Playnite.SDK.Models.TrackingMode]::OriginalProcess
                $game.GameActions = New-Object 'System.Collections.ObjectModel.ObservableCollection[Playnite.SDK.Models.GameAction]'
                $game.GameActions.Add($a)
                $game.CategoryIds = New-Object 'System.Collections.Generic.List[Guid]'; $game.CategoryIds.Add($cat.Id)
                $db.Games.Add($game); $__logger.Info("ConsoleMedia: added '$($e.name)'")
            } else {
                $changed = $false
                $a = @($game.GameActions | Where-Object { $_.IsPlayAction }) | Select-Object -First 1
                if ($a -and ($a.Path -ne $exe -or "$($a.Arguments)" -ne $args_)) {
                    $a.Path = $exe; $a.Arguments = $args_; $a.WorkingDir = Split-Path $exe; $changed = $true
                    $__logger.Info("ConsoleMedia: updated how '$($e.name)' starts")
                }
                if ($a -and $a.TrackingMode -ne [Playnite.SDK.Models.TrackingMode]::OriginalProcess) {
                    $a.TrackingMode = [Playnite.SDK.Models.TrackingMode]::OriginalProcess; $changed = $true
                }
                if ($e.sort -and $game.SortingName -ne $e.sort) { $game.SortingName = $e.sort; $changed = $true }
                if (-not $game.CategoryIds -or -not $game.CategoryIds.Contains($cat.Id)) {
                    if (-not $game.CategoryIds) { $game.CategoryIds = New-Object 'System.Collections.Generic.List[Guid]' }
                    $game.CategoryIds.Add($cat.Id); $changed = $true
                }
                foreach ($o in $other) { if ($game.CategoryIds.Remove($o.Id)) { $changed = $true } }   # moved to another row
                if ($changed) { $db.Games.Update($game) }
            }
        }

        $art = @{}
        foreach ($d in $artDirs) { Get-ChildItem $d -Directory -ErrorAction SilentlyContinue | ForEach-Object { $art[$_.Name] = $_.FullName } }
        foreach ($game in @($db.Games | Where-Object { $art.ContainsKey((& $safe $_.Name)) })) {
            $dir = $art[(& $safe $game.Name)]
            $ver = (Get-Content (Join-Path $dir 'art.txt') -ErrorAction SilentlyContinue) -join ''; if (-not $ver) { $ver = '1' }
            if ($game.Notes -eq "art:$ver") { continue }
            foreach ($pair in @(@('CoverImage', 'cover.png'), @('BackgroundImage', 'background.png'), @('Icon', 'icon.png'))) {
                $file = Join-Path $dir $pair[1]
                if (-not (Test-Path $file)) { continue }
                if (-not [string]::IsNullOrEmpty($game.($pair[0]))) { $db.RemoveFile($game.($pair[0])) }
                $game.($pair[0]) = $db.AddFile($file, $game.Id)
            }
            if (Test-Path (Join-Path $dir 'Logo.png')) {
                $logo = Join-Path $PlayniteApi.Paths.ConfigurationPath "ExtraMetadata\games\$($game.Id)\Logo.png"
                New-Item -ItemType Directory -Force (Split-Path $logo) | Out-Null
                Copy-Item (Join-Path $dir 'Logo.png') $logo -Force
            }
            $game.Notes = "art:$ver"; $db.Games.Update($game); $__logger.Info("ConsoleMedia: art for '$($game.Name)' (art:$ver)")
        }
    } catch {
        $__logger.Error("ConsoleMedia: $($_.Exception.Message)")
    }
}

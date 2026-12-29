# Media and Utilities rows for the console: adds the tiles in entries.json (and C:\ProgramData\my-console\media.json, your own, which
# wins on the same name) when the app is installed, keeps their launch command as listed, puts them in the Media category / filter preset
# (or Utilities, for an entry with "row": "Utilities")
# (an entry's "sort" is its sorting name, so "01" puts it first), and applies art from media\<name>\
# (or C:\ProgramData\my-console\assets\media\<name>\) to any game with that name. Bump art.txt to replace art.
# Tiles track only the process they start: a browser can leave other processes behind that keep a tile "running".
# Games added with the Add game tile (C:\ProgramData\my-console\added\games.json, art in added\art, "row": "Games") go in the Games row; they're added
# again as soon as that tile closes, so they show without restarting Playnite.
function OnApplicationStarted() { Sync-Console }
function OnLibraryUpdated() { Hide-Rows }   # after the start's library update: Selene adds its rows late on a new library
function OnGameStopped() { param($evnArgs) if ($evnArgs.Game.Name -eq 'Add game') { Sync-Console } }

# The console's rows only: Games, Media and Utilities. Any other row Playnite or Selene adds (All, Favorites, Most Played,
# Recently Played...) is hidden once; one switched back on in Selene's settings stays (the names are in hidden-rows.txt).
# Playnite keeps the active row's filter even once that row is hidden (an empty screen), so a console row is applied first.
function Hide-Rows()
{
    try {
        $db = $PlayniteApi.Database; $keep = 'Games', 'Media', 'Utilities'
        $list = Join-Path $env:APPDATA 'Playnite\ExtensionsData\ConsoleMedia\hidden-rows.txt'
        $done = @(Get-Content $list -ErrorAction SilentlyContinue)
        $hide = @($db.FilterPresets | Where-Object { $_.ShowInFullscreeQuickSelection -and $keep -notcontains $_.Name -and $done -notcontains $_.Name })
        if (-not $hide) { return }
        $mv = $PlayniteApi.MainView
        $to = $db.FilterPresets | Where-Object { $keep -contains $_.Name } | Sort-Object { $keep.IndexOf($_.Name) } | Select-Object -First 1
        if ($to -and ($hide.Id -contains $mv.GetActiveFilterPreset() -or $mv.GetCurrentFilterSettings().Favorite)) { $mv.ApplyFilterPreset($to.Id) }
        foreach ($p in $hide) { $p.ShowInFullscreeQuickSelection = $false; $db.FilterPresets.Update($p) }
        New-Item -ItemType Directory (Split-Path $list) -Force | Out-Null
        Add-Content $list $hide.Name
        $__logger.Info("ConsoleMedia: rows hidden: $($hide.Name -join ', ')")
    } catch { $__logger.Warn("ConsoleMedia: rows kept: $($_.Exception.Message)") }
}

function Sync-Console()
{
    $db = $PlayniteApi.Database
    $here = Join-Path $env:APPDATA 'Playnite\Extensions\ConsoleMedia'
    $artDirs = @((Join-Path $here 'media'), 'C:\ProgramData\my-console\assets\media', 'C:\ProgramData\my-console\added\art')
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

        # a Games row for everything else (no category, or any other than the console's): Selene shows the rows as tabs
        if (-not ($db.FilterPresets | Where-Object { $_.Name -eq 'Games' })) {
            try {
                # built item by item: on a new library (no other categories) PowerShell's array cast tried to make one Guid of it
                $ids = New-Object 'Collections.Generic.List[Guid]'; $ids.Add([Guid]::Empty)
                foreach ($cat in $db.Categories) { if ($rowFor.Values.Id -notcontains $cat.Id) { $ids.Add($cat.Id) } }
                $p = New-Object 'Playnite.SDK.Models.FilterPreset'; $p.Name = 'Games'; $p.ShowInFullscreeQuickSelection = $true
                $p.Settings = New-Object 'Playnite.SDK.Models.FilterPresetSettings'
                $p.Settings.Category = [Playnite.SDK.Models.IdItemFilterItemProperties]::new($ids)
                $db.FilterPresets.Add($p)
            } catch { $__logger.Warn("ConsoleMedia: no Games filter preset: $($_.Exception.Message)") }
        }

        Hide-Rows

        $byName = [ordered]@{}
        foreach ($e in (Get-Content (Join-Path $here 'entries.json') -Raw | ConvertFrom-Json)) { $byName[$e.name] = $e }
        foreach ($f in 'C:\ProgramData\my-console\media.json', 'C:\ProgramData\my-console\added\games.json') {
            if (Test-Path $f) { foreach ($e in (Get-Content $f -Raw | ConvertFrom-Json)) { $byName[$e.name] = $e } }
        }
        foreach ($e in $byName.Values) {
            $cat = $rowFor[$(if ($e.row) { $e.row } else { 'Media' })]; $other = @($rowFor.Values | Where-Object { -not $cat -or $_.Id -ne $cat.Id })   # Games: no category
            $exe = [Environment]::ExpandEnvironmentVariables($e.path)
            $args_ = if ($e.args) { [Environment]::ExpandEnvironmentVariables($e.args) } else { '' }
            $need = if ($e.requires) { [Environment]::ExpandEnvironmentVariables($e.requires) } else { $exe }
            if (-not (Test-Path $need)) { continue }
            $game = $db.Games | Where-Object { $_.Name -eq $e.name } | Select-Object -First 1
            if (-not $game) {   # renamed: the tile that starts the same program (and, outside Games, with the same arguments) takes the new name
                $game = $db.Games | Where-Object { -not $byName.Contains($_.Name) -and @($_.GameActions | Where-Object { $_.IsPlayAction -and $_.Path -eq $exe -and ($e.row -eq 'Games' -or "$($_.Arguments)" -eq $args_) }).Count } | Select-Object -First 1
                if ($game) { $__logger.Info("ConsoleMedia: '$($game.Name)' is now '$($e.name)'"); $game.Name = $e.name; $game.SortingName = $null; $db.Games.Update($game) }
            }
            if (-not $game) {
                $game = New-Object 'Playnite.SDK.Models.Game' $e.name
                # only games get a folder: Selene marks a game running while anything runs from its folder (Audio Lab's own
                # sound watcher, any PowerShell), and its Close Game ends everything there
                $game.IsInstalled = $true; $game.Description = $e.description
                if ($e.row -eq 'Games') { $game.InstallDirectory = Split-Path $exe }
                if ($e.sort) { $game.SortingName = $e.sort }
                $a = New-Object 'Playnite.SDK.Models.GameAction'
                $a.Name = 'Open'; $a.Type = [Playnite.SDK.Models.GameActionType]::File; $a.IsPlayAction = $true
                $a.Path = $exe; $a.Arguments = $args_; $a.WorkingDir = Split-Path $exe
                $a.TrackingMode = [Playnite.SDK.Models.TrackingMode]::OriginalProcess
                $game.GameActions = New-Object 'System.Collections.ObjectModel.ObservableCollection[Playnite.SDK.Models.GameAction]'
                $game.GameActions.Add($a)
                $game.CategoryIds = New-Object 'System.Collections.Generic.List[Guid]'; if ($cat) { $game.CategoryIds.Add($cat.Id) }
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
                if ($e.row -ne 'Games' -and ($game.InstallDirectory -or $game.IsRunning)) { $game.InstallDirectory = $null; $game.IsRunning = $false; $changed = $true }
                if ($e.sort -and $game.SortingName -ne $e.sort) { $game.SortingName = $e.sort; $changed = $true }
                if ($e.description -and -not $game.Description) { $game.Description = $e.description; $changed = $true }
                if ($cat -and (-not $game.CategoryIds -or -not $game.CategoryIds.Contains($cat.Id))) {
                    if (-not $game.CategoryIds) { $game.CategoryIds = New-Object 'System.Collections.Generic.List[Guid]' }
                    $game.CategoryIds.Add($cat.Id); $changed = $true
                }
                foreach ($o in $other) { if ($game.CategoryIds -and $game.CategoryIds.Remove($o.Id)) { $changed = $true } }   # moved to another row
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
        # what Playnite already has, so the Add game tile leaves those out: names and the programs they start
        if (Test-Path 'C:\ProgramData\my-console\added') {
            @(foreach ($g in $db.Games) {
                $g.Name
                foreach ($a in @($g.GameActions | Where-Object { $_.Path })) { $a.Path -replace '\{InstallDir\}', "$($g.InstallDirectory)" }
            }) | Set-Content 'C:\ProgramData\my-console\added\library.txt'
        }
    } catch {
        $__logger.Error("ConsoleMedia: $($_.Exception.Message)")
    }
}

# Playnite: your library from the snapshot (restored once per PC), or a fresh install that starts in fullscreen
# with Selene, its add-ons and the console's rows (files\playnite\ConsoleMedia).
$pnProgram = "$Local\Playnite"; $pnData = "$Roaming\Playnite"
$pnExe = "$pnProgram\Playnite.DesktopApp.exe"
function Give-ToUser([string]$Path) { & icacls $Path /setowner $User.Account /T /C /Q | Out-Null; & icacls $Path /reset /T /C /Q | Out-Null }

Step 'Playnite' {
    if (-not $Cfg.playnite) { Skip 'off'; return }
    if ($M -and $M.playnite -and ($Restore -or -not (Test-Path $pnExe))) {
        Stop-App Playnite.DesktopApp, Playnite.FullscreenApp
        Copy-Changed "$Snap\Playnite\program" $pnProgram
        Copy-Changed "$Snap\Playnite\data" $pnData
        Give-ToUser $pnProgram; Give-ToUser $pnData
        return "restored $($M.playnite.version) from the snapshot"
    }
    if (-not (Test-Path "$pnData\config.json")) {
        # first start goes straight to fullscreen with Selene, no first-run wizard (which is what sets the library's place)
        New-Item -ItemType Directory $pnData -Force | Out-Null
        @{ FirstTimeWizardComplete = $true; StartInFullscreen = $true; DatabasePath = '%AppData%\Playnite\library' } | ConvertTo-Json | Set-Content "$pnData\config.json" -Encoding UTF8
        @{ Theme = $Cfg.playnite_addons[0].id; HorizontalLayout = $true; MinimizeAfterGameStartup = $false } | ConvertTo-Json | Set-Content "$pnData\fullscreenConfig.json" -Encoding UTF8
        Give-ToUser $pnData; Changed
    }
    if (Test-Path $pnExe) { return }
    $a = Get-GitHubAsset $Cfg.playnite_repo '^Playnite\d+\.exe$'
    $setup = Get-Download $a.Url $a.Name $a.Sha256
    Invoke-AsUser $setup '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' 600 | Out-Null   # per-user install
    if (-not (Test-Path $pnExe)) { throw "Playnite $($a.Version) did not install" }
    Stop-App Playnite.DesktopApp, Playnite.FullscreenApp
    Remove-Item "$pnData\safestart.flag" -ErrorAction SilentlyContinue   # closed while starting: it would offer safe mode at the next start
    Changed; "installed $($a.Version)"
}

Step 'Playnite theme and add-ons' {
    if (-not ($Cfg.playnite -and (Test-Path $pnExe))) { Skip 'no Playnite'; return }
    foreach ($addon in $Cfg.playnite_addons) {
        $dest = "$pnData\$($addon.kind)\$($addon.id)"
        if (Test-Path $dest) { continue }
        $zip = Get-Download $addon.url "$(Split-Path $addon.url -Leaf).zip" $addon.sha256
        Expand-Archive $zip $dest -Force; Give-ToUser $dest; Changed
        $addon.id.Split('_')[0]
    }
}

# Ludusavi backs up a game's saves when it closes; its Playnite add-on needs the program, put where Selene's own setup
# check would put it
Step 'Game save backups (Ludusavi)' {
    if (-not (Test-Path "$pnData\Extensions\mtkennerly.ludusavi")) { Skip 'no Ludusavi add-on'; return }
    $exe = "$pnData\ExtensionsData\cd424c29-97f4-4dd0-aa66-4d8e01cc8724\Ludusavi\ludusavi.exe"
    if (-not (Test-Installed $exe (Get-PinSha 'mtkennerly/ludusavi'))) {
        $a = Get-GitHubAsset 'mtkennerly/ludusavi' '^ludusavi-v[\d.]+-win64\.zip$'
        Expand-Archive (Get-Download $a.Url $a.Name $a.Sha256) (Split-Path $exe) -Force
        Set-Installed $exe $a.Sha256; Give-ToUser (Split-Path $exe); Changed; "installed $($a.Version)"
    }
    $f = "$pnData\ExtensionsData\72e2de43-d859-44d8-914e-4277741c8208\config.json"   # the add-on's settings
    $c = if (Test-Path $f) { Get-Content $f -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
    if ($c.ExecutablePath -ne $exe) {
        New-Item -ItemType Directory (Split-Path $f) -Force | Out-Null
        $c | Add-Member ExecutablePath $exe -Force; [IO.File]::WriteAllText($f, ($c | ConvertTo-Json -Depth 10)); Give-ToUser (Split-Path $f); Changed
    }
}

Step 'Playnite Media row' {
    if (-not ($Cfg.playnite -and (Test-Path $pnExe))) { Skip 'no Playnite'; return }
    $ext = "$pnData\Extensions"
    $before = $Run.Changed
    foreach ($x in 'ConsoleMedia', 'GameControls') {
        $Run.Changed = $false; Copy-Changed "$Root\files\playnite\$x" "$ext\$x"
        if ($Run.Changed) { Give-ToUser "$ext\$x"; $before = $true }
    }
    $Run.Changed = $before
    # the single-tile extensions it replaces
    foreach ($old in 'AddAudioLab', 'AddNuvioDeckPatch', 'AddSpotify', 'MediaArt', 'AddNuvioDeck', 'AddOnePace') {
        if (Test-Path "$ext\$old") { Remove-Item "$ext\$old" -Recurse -Force; Changed }
    }
    if (Test-Path "$Data\assets\media") { & icacls "$Data\assets\media" /grant '*S-1-5-32-545:(OI)(CI)RX' /C /Q | Out-Null }
}

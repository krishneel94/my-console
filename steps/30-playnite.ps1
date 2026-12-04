# Playnite: your library from the snapshot (restored once per PC), or a fresh install that starts in fullscreen
# with Solaris, its add-ons and the Media row (files\playnite\ConsoleMedia).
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
        # first start goes straight to fullscreen with Solaris, no first-run wizard
        New-Item -ItemType Directory $pnData -Force | Out-Null
        @{ FirstTimeWizardComplete = $true; StartInFullscreen = $true } | ConvertTo-Json | Set-Content "$pnData\config.json" -Encoding UTF8
        @{ Theme = $Cfg.playnite_addons[0].id; HorizontalLayout = $true } | ConvertTo-Json | Set-Content "$pnData\fullscreenConfig.json" -Encoding UTF8
        Give-ToUser $pnData; Changed
    }
    if (Test-Path $pnExe) { return }
    $a = Get-GitHubAsset $Cfg.playnite_repo '^Playnite\d+\.exe$'
    $setup = Get-Download $a.Url $a.Name $a.Sha256
    Invoke-AsUser $setup '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' 600 | Out-Null   # per-user install
    if (-not (Test-Path $pnExe)) { throw "Playnite $($a.Version) did not install" }
    Stop-App Playnite.DesktopApp, Playnite.FullscreenApp
    Changed; "installed $($a.Version)"
}

Step 'Playnite theme and add-ons' {
    if (-not ($Cfg.playnite -and (Test-Path $pnExe))) { Skip 'no Playnite'; return }
    foreach ($addon in $Cfg.playnite_addons) {
        $dest = "$pnData\$($addon.kind)\$($addon.id)"
        if (Test-Path $dest) { continue }
        $y = (Invoke-WebRequest $addon.manifest -UseBasicParsing -UserAgent 'my-console').Content
        $pkgs = [regex]::Matches($y, '(?ms)^\s*-\s*Version:\s*([\d.]+).*?PackageUrl:\s*(\S+)') | ForEach-Object {
            $v = $_.Groups[1].Value; if ($v -notmatch '\.') { $v += '.0' }
            [pscustomobject]@{ V = [version]$v; Url = $_.Groups[2].Value }
        }
        $pkg = $pkgs | Sort-Object V | Select-Object -Last 1
        if (-not $pkg) { throw "no package in $($addon.manifest)" }
        $zip = Get-Download $pkg.Url "$($addon.id)_$($pkg.V).zip"
        Expand-Archive $zip $dest -Force; Give-ToUser $dest; Changed
        "$($addon.id.Split('_')[0]) $($pkg.V)"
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

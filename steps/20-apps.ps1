# Helper apps built from files\apps, the photo screensaver, Spotify and per-game preferences.
$forms = 'System.Windows.Forms.dll', 'System.Drawing.dll'

Step 'Helpers (pointer auto-hide, Audio Lab, screensaver)' {
    Protect-Dir 'C:\ProgramData\NuvioCursorHide'
    Protect-Dir 'C:\ProgramData\AudioLab' 'upmix.ini', 'selftest.txt'
    Protect-Dir 'C:\ProgramData\AlbumScreensaver' 'hidden.txt', 'last.log'
    Build-CSharp "$Root\files\apps\NuvioCursorHide.cs" 'C:\ProgramData\NuvioCursorHide\NuvioCursorHide.exe'
    Build-CSharp "$Root\files\apps\AudioLab.cs" 'C:\ProgramData\AudioLab\AudioLab.exe' $forms
    Build-CSharp "$Root\files\apps\AlbumScreensaver.cs" 'C:\ProgramData\AlbumScreensaver\AlbumScreensaver.scr' ($forms + 'System.Web.Extensions.dll')
    Set-LogonTask 'Nuvio Cursor Hide' 'C:\ProgramData\NuvioCursorHide\NuvioCursorHide.exe' '3000'
}

Step 'Photo screensaver (Google Photos album)' {
    $d = 'C:\ProgramData\AlbumScreensaver'
    if ($Restore -and (Test-Path "$Snap\AlbumScreensaver\config.ini")) { Copy-Changed "$Snap\AlbumScreensaver" $d }
    if ($Cfg.album_link) {
        $lines = if (Test-Path "$d\config.ini") { @(Get-Content "$d\config.ini" | Where-Object { $_ -notmatch '^album=' }) } else { @('hidealbum=', 'seconds=10') }
        $want = @("album=$($Cfg.album_link)") + $lines
        if (((Get-Content "$d\config.ini" -ErrorAction SilentlyContinue) -join "`n") -ne ($want -join "`n")) { Set-Content "$d\config.ini" $want -Encoding Ascii; Changed }
    }
    if (-not (Select-String -Path "$d\config.ini" -Pattern '^album=http' -Quiet -ErrorAction SilentlyContinue)) { Skip 'no album link (setup.cmd -Configure)'; return }
    Use-UserHive { param($U)
        Set-Reg "$U\Control Panel\Desktop" 'SCRNSAVE.EXE' "$d\AlbumScreensaver.scr" String
        Set-Reg "$U\Control Panel\Desktop" 'ScreenSaveActive' '1' String
    }
}

Step 'Spotify' {
    if (-not $Cfg.spotify) { Skip 'off'; return }
    $exe = "$Roaming\Spotify\Spotify.exe"
    if (Test-Path $exe) { return }
    $setup = Get-Download 'https://download.scdn.co/SpotifySetup.exe' 'SpotifySetup.exe' -Signer 'Spotify'
    Invoke-AsUser $setup '/silent' 300 | Out-Null     # per-user install; it refuses to run elevated
    $t = 0; while (-not (Test-Path $exe) -and $t -lt 120) { Start-Sleep 5; $t += 5 }
    if (-not (Test-Path $exe)) { throw 'Spotify did not install' }
    Stop-App Spotify      # launched from Playnite, not at sign-in
    Use-UserHive { param($U) if ((Get-ItemProperty "$U\Software\Microsoft\Windows\CurrentVersion\Run" -ErrorAction SilentlyContinue).Spotify) { Remove-ItemProperty "$U\Software\Microsoft\Windows\CurrentVersion\Run" -Name Spotify } }
    Changed
}

Step 'Game preferences (button prompts)' {
    # Longshot (Ocarina of Time port): 0 Auto 1 Switch 2 Xbox 3 PS4 4 PS5 5 Steam Deck 6 Keyboard
    $want = if ($Cfg.controller -eq 'xbox') { 2 } else { $Cfg.longshot_button_prompts }
    $files = @(Get-ChildItem "$($User.Profile)\LongshotLauncher" -Recurse -Filter longshot_options.ini -ErrorAction SilentlyContinue)
    if (-not $files) { Skip 'no supported games installed'; return }
    foreach ($f in $files) {
        $s = [IO.File]::ReadAllText($f.FullName)
        if ($s -match '(?m)^button_prompts=(\d+)' -and $Matches[1] -ne "$want") {
            [IO.File]::WriteAllText($f.FullName, ($s -replace '(?m)^button_prompts=\d+', "button_prompts=$want")); Changed
        }
    }
}

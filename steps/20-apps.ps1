# Helper apps built from files\apps, the photo screensaver, Spotify and per-game preferences.
$forms = 'System.Windows.Forms.dll', 'System.Drawing.dll'
$wpf = @('PresentationFramework', 'PresentationCore', 'WindowsBase' | ForEach-Object { "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\$_.dll" }) + 'System.Xaml.dll'

Step 'Helpers (pointer auto-hide, Audio Lab, Bluetooth, Power, Add game, Display, screensaver)' {
    Protect-Dir 'C:\ProgramData\NuvioCursorHide'
    Protect-Dir 'C:\ProgramData\AudioLab' 'upmix.ini', 'selftest.txt'
    Protect-Dir 'C:\ProgramData\AlbumScreensaver' 'hidden.txt', 'last.log'
    Build-CSharp "$Root\files\apps\NuvioCursorHide.cs" 'C:\ProgramData\NuvioCursorHide\NuvioCursorHide.exe'
    Build-CSharp "$Root\files\apps\AudioLab.cs" 'C:\ProgramData\AudioLab\AudioLab.exe' $forms
    Protect-Dir 'C:\ProgramData\Bluetooth'
    Build-CSharp "$Root\files\apps\Bluetooth.cs" 'C:\ProgramData\Bluetooth\Bluetooth.exe' $forms
    Protect-Dir 'C:\ProgramData\Power'
    Build-CSharp "$Root\files\apps\Power.cs" 'C:\ProgramData\Power\Power.exe' $forms
    Protect-Dir 'C:\ProgramData\AddGame'
    Build-CSharp "$Root\files\apps\AddGame.cs" 'C:\ProgramData\AddGame\AddGame.exe' ($forms + 'System.Web.Extensions.dll')
    $added = 'C:\ProgramData\my-console\added'   # the games the Add game tile finds, written from Playnite as the console account
    if (-not (Test-Path $added)) { New-Item -ItemType Directory $added | Out-Null; & icacls $added /grant '*S-1-5-32-545:(OI)(CI)M' /C /Q | Out-Null; Changed }
    Copy-Changed "$Root\files\apps\restart-to-bios.ps1" 'C:\ProgramData\Power\restart-to-bios.ps1'
    Set-SystemTask 'Restart to BIOS' 'C:\ProgramData\Power\restart-to-bios.ps1' -Minutes 1
    Protect-Dir 'C:\ProgramData\Display'
    Build-CSharp "$Root\files\apps\Display.cs" 'C:\ProgramData\Display\Display.exe' $wpf
    $c = 'C:\ProgramData\AudioLab\controller.txt'   # Audio Lab names the buttons as printed on this pad
    if ((Get-Content $c -ErrorAction SilentlyContinue) -ne $Cfg.controller) { Set-Content $c $Cfg.controller; Changed }
    Protect-Dir 'C:\ProgramData\Front'   # starts Task Manager and PowerShell for their tiles, in front
    Build-CSharp "$Root\files\apps\Front.cs" 'C:\ProgramData\Front\Front.exe'
    Build-CSharp "$Root\files\apps\AlbumScreensaver.cs" 'C:\ProgramData\AlbumScreensaver\AlbumScreensaver.scr' ($forms + 'System.Web.Extensions.dll')
    Set-LogonTask 'Nuvio Cursor Hide' 'C:\ProgramData\NuvioCursorHide\NuvioCursorHide.exe' '3000'
}

Step 'Welcome (first-start pages on the TV)' {
    Protect-Dir 'C:\ProgramData\Welcome' 'done.txt'
    $new = -not (Test-Path 'C:\ProgramData\Welcome\Welcome.exe')   # first time this PC gets Welcome
    Build-CSharp "$Root\files\apps\Welcome.cs" 'C:\ProgramData\Welcome\Welcome.exe' $forms
    # shown once, after a new install; never after an update or a snapshot restore
    $done = 'C:\ProgramData\Welcome\done.txt'
    if ((($Updating -and $new) -or $M) -and -not (Get-Content $done -ErrorAction SilentlyContinue)) { Set-Content $done "skipped: $(if ($M) { 'snapshot' } else { 'update' })"; Changed }
    Set-LogonTask 'Welcome' 'C:\ProgramData\Welcome\Welcome.exe' '--first-run' 25
}

Step 'Photo screensaver (Google Photos album)' {
    $d = 'C:\ProgramData\AlbumScreensaver'
    if ($Restore -and (Test-Path "$Snap\AlbumScreensaver\config.ini")) { Copy-Changed "$Snap\AlbumScreensaver" $d }
    # photos you hid, from the private folder (assets\screensaver\hidden.txt), on a new install only
    if ((Test-Path "$Data\assets\screensaver\hidden.txt") -and -not (Get-Content "$d\hidden.txt" -ErrorAction SilentlyContinue)) { Copy-Item "$Data\assets\screensaver\hidden.txt" "$d\hidden.txt" -Force; Changed }
    if ($Cfg.album_link) {
        $lines = if (Test-Path "$d\config.ini") { @(Get-Content "$d\config.ini" | Where-Object { $_ -notmatch '^album=' }) } else { @('hidealbum=', 'seconds=10') }
        $want = @("album=$($Cfg.album_link)") + $lines
        if (((Get-Content "$d\config.ini" -ErrorAction SilentlyContinue) -join "`n") -ne ($want -join "`n")) { Set-Content "$d\config.ini" $want -Encoding Ascii; Changed }
    }
    if (-not (Select-String -Path "$d\config.ini" -Pattern '^album=http' -Quiet -ErrorAction SilentlyContinue)) { Skip 'no album link (setup.cmd -Configure)'; return }
    Use-UserHive { param($U)
        Set-Reg "$U\Control Panel\Desktop" 'SCRNSAVE.EXE' "$d\AlbumScreensaver.scr" String
        Set-Reg "$U\Control Panel\Desktop" 'ScreenSaveActive' '1' String
        Set-Reg "$U\Control Panel\Desktop" 'ScreenSaveTimeOut' "$(60 * $Cfg.screensaver_minutes)" String
    }
}

Step 'Spotify' {
    if (-not $Cfg.spotify) { Skip 'off'; return }
    $exe = "$Roaming\Spotify\Spotify.exe"
    if (-not (Test-Path $exe)) {
        $setup = Get-Download 'https://download.scdn.co/SpotifySetup.exe' 'SpotifySetup.exe' -Signer 'Spotify'
        Invoke-AsUser $setup '/silent' 300 | Out-Null     # per-user install; it refuses to run elevated
        $t = 0; while (-not (Test-Path $exe) -and $t -lt 120) { Start-Sleep 5; $t += 5 }
        if (-not (Test-Path $exe)) { throw 'Spotify did not install' }
        Stop-App Spotify      # launched from Playnite, not at sign-in
        Changed
    }
    # Spotify adds itself back to sign-in each time it opens, then pops up over Playnite. Switch it off where
    # Task Manager's Startup tab does, which Spotify leaves alone.
    Use-UserHive { param($U)
        $k = "$U\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"
        if (-not (Test-Path $k)) { New-Item $k -Force | Out-Null }
        $cur = (Get-ItemProperty $k -Name Spotify -ErrorAction SilentlyContinue).Spotify
        if (-not $cur -or $cur[0] -ne 3) { Set-ItemProperty $k -Name Spotify -Value ([byte[]](3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)) -Type Binary; Changed }
    }
}

Step 'On-screen keyboard (L3+Start) and Spotify button card' {
    if (-not $Cfg.keyboard) { Skip 'off'; return }
    Protect-Dir 'C:\ProgramData\ConsolePad'
    $stamp = 'C:\ProgramData\ConsolePad\ConsolePad.exe.sha256'; $was = Get-Content $stamp -ErrorAction SilentlyContinue
    Build-CSharp "$Root\files\apps\ConsolePad.cs" 'C:\ProgramData\ConsolePad\ConsolePad.exe' ($forms + 'System.Web.Extensions.dll')
    Copy-Changed "$Root\files\apps\controls.txt" 'C:\ProgramData\ConsolePad\controls.txt'
    # "hey console": Vosk (offline speech to text) and its small English model, next to ConsolePad
    $vosk = 'C:\ProgramData\ConsolePad\vosk'
    if ($Cfg.voice_commands -and -not (Test-Path "$vosk\model\am")) {
        Expand-Archive (Get-Download $Cfg.vosk_url 'vosk-win64.zip' $Cfg.vosk_sha256) "$Cache\vosk" -Force
        Expand-Archive (Get-Download $Cfg.vosk_model_url 'vosk-model.zip' $Cfg.vosk_model_sha256) "$Cache\vosk-model" -Force
        New-Item -ItemType Directory $vosk -Force | Out-Null
        Get-ChildItem "$Cache\vosk" -Recurse -Filter *.dll | Copy-Item -Destination $vosk -Force
        Copy-Item (Get-ChildItem "$Cache\vosk-model" -Directory | Select-Object -First 1).FullName "$vosk\model" -Recurse -Force
        Changed
    }
    $flags = @(if ($Cfg.controller -ne 'xbox') { '--playstation' }) + @(if ($Cfg.spotify -and $Cfg.spotify_card) { '--spotify' }) + @(if ($Cfg.voice_commands) { '--listen' })
    Set-LogonTask 'Console Pad' 'C:\ProgramData\ConsolePad\ConsolePad.exe' ($flags -join ' ') 10
    # a copy left running is now ConsolePad.exe.old, which JoyXoff's keyboard profile doesn't match: restart it
    if ((Get-Content $stamp) -ne $was -and (Get-Process ConsolePad -ErrorAction SilentlyContinue)) {
        Stop-Process -Name ConsolePad -Force; Start-ScheduledTask 'Console Pad'
    }
    # Windows' touch keyboard pops up over text boxes when no keyboard is plugged in; this one replaces it
    Use-UserHive { param($U) foreach ($n in 'TouchKeyboardTapInvoke', 'EnableDesktopModeAutoInvoke') { Set-Reg "$U\Software\Microsoft\TabletTip\1.7" $n 0 } }
}

Step 'Spotify allowed on private networks' {
    # Spotify Connect listens on the network; without a rule Windows asks the first time Spotify opens, mid-couch
    $exe = "$Roaming\Spotify\Spotify.exe"
    if (-not ($Cfg.spotify -and (Test-Path $exe))) { Skip 'no Spotify'; return }
    if (Get-NetFirewallApplicationFilter -Program $exe -ErrorAction SilentlyContinue) { return }   # already decided
    New-NetFirewallRule -DisplayName 'Spotify (my-console)' -Direction Inbound -Program $exe -Action Allow -Profile Private | Out-Null
    Changed
}

Step 'YouTube (VacuumTube, the TV interface)' {
    if (-not $Cfg.youtube) { Skip 'off'; return }
    $exe = "$Local\Programs\VacuumTube\VacuumTube.exe"
    if (-not (Test-Installed $exe (Get-PinSha $Cfg.vacuumtube_repo))) {
        $a = Get-GitHubAsset $Cfg.vacuumtube_repo '^VacuumTube-Setup\.exe$'
        Stop-App VacuumTube
        Invoke-AsUser (Get-Download $a.Url $a.Name $a.Sha256) '/S' 300 | Out-Null   # per-user install
        if (-not (Test-Path $exe)) { throw 'VacuumTube did not install' }
        Set-Installed $exe $a.Sha256; Changed
    }
    # casting from a phone listens on the network; without a rule Windows asks the first time it opens
    if (-not (Get-NetFirewallApplicationFilter -Program $exe -ErrorAction SilentlyContinue)) {
        New-NetFirewallRule -DisplayName 'VacuumTube (my-console)' -Direction Inbound -Program $exe -Action Allow -Profile Private | Out-Null; Changed
    }
}

Step 'Voice typing (Handy)' {
    # The keyboard's voice key starts and stops it; it types what you say into the app's box, all on this PC
    if (-not ($Cfg.voice_typing -and $Cfg.keyboard)) { Skip 'off'; return }
    $exe = "$Local\Handy\handy.exe"
    $new = -not (Test-Installed $exe (Get-PinSha $Cfg.handy_repo))
    if ($new) {
        $a = Get-GitHubAsset $Cfg.handy_repo '^Handy_[\d.]+_x64-setup\.exe$'
        Stop-App handy
        Invoke-AsUser (Get-Download $a.Url $a.Name $a.Sha256) '/S' 300 | Out-Null   # per-user install
        if (-not (Test-Path $exe)) { throw 'Handy did not install' }
        Set-Installed $exe $a.Sha256; Changed
    }
    $repo, $file, $rev, $sha = $Cfg.handy_model
    $hub = "$($User.Profile)\.cache\huggingface\hub\models--$($repo -replace '/', '--')"
    $model = "$hub\snapshots\$rev\$file"
    if (-not (Test-Path $model)) {
        New-Item -ItemType Directory (Split-Path $model), "$hub\refs" -Force | Out-Null
        Move-Item (Get-Download "https://huggingface.co/$repo/resolve/$rev/$file" $file $sha) $model
        [IO.File]::WriteAllText("$hub\refs\main", $rev); Changed
    }
    # Without these Handy opens its first-run or What's New window over Playnite
    $want = @{ selected_model = "$repo/$file"; onboarding_completed = $true; start_hidden = $true; show_whats_new_on_update = $false }
    $mic = Get-PnpDevice -Class AudioEndpoint -PresentOnly -ErrorAction SilentlyContinue |
        Where-Object { $_.FriendlyName -match 'DualSense' -and $_.InstanceId -like 'SWD\MMDEVAPI\{0.0.1.*' } | Select-Object -First 1
    if ($mic) { $want.selected_microphone = $mic.FriendlyName }
    $store = "$Roaming\com.pais.handy\settings_store.json"
    $json = if (Test-Path $store) { Get-Content $store -Raw -Encoding UTF8 | ConvertFrom-Json } else { [pscustomobject]@{ settings = [pscustomobject]@{} } }
    $diff = @($want.Keys | Where-Object { $json.settings.$_ -ne $want[$_] })
    if ($diff) {
        Stop-App handy   # it would write its own copy back
        foreach ($k in $diff) { $json.settings | Add-Member $k $want[$k] -Force }
        New-Item -ItemType Directory (Split-Path $store) -Force | Out-Null
        [IO.File]::WriteAllText($store, ($json | ConvertTo-Json -Depth 10)); Changed
    }
    Set-LogonTask 'Handy' $exe '--start-hidden' 15
    if ($diff -or $new) { Start-ScheduledTask 'Handy' }
}

Step 'Firefox (the Browser)' {
    # Firefox ESR: open source, policies work on any PC, and it can run our own extension without a Mozilla account
    if (-not $Cfg.firefox) { Skip 'off'; return }
    $dir = 'C:\Program Files\Mozilla Firefox'
    if (-not (Test-Path "$dir\firefox.exe")) {   # it updates itself after this
        $msi = Get-Download 'https://download.mozilla.org/?product=firefox-esr-msi-latest-ssl&os=win64&lang=en-US' 'FirefoxESR.msi' -Signer 'Mozilla Corporation'
        Install-Exe 'msiexec.exe' "/i `"$msi`" /qn /norestart DESKTOP_SHORTCUT=false TASKBAR_SHORTCUT=false REGISTER_DEFAULT_AGENT=false"   # the agent hung the install once
    }
    if ((Get-Content "$dir\defaults\pref\channel-prefs.js" -Raw -ErrorAction SilentlyContinue) -notmatch '"esr"') { Note 'Firefox here is not ESR, so the video links extension will not load. Uninstall Firefox and run setup again for ESR.' }
    # ESR honors this pref (release Firefox does not): our extension installs without Mozilla signing it
    $prefs = @{ "$dir\defaults\pref\autoconfig.js" = "pref(`"general.config.filename`", `"my-console.cfg`");`npref(`"general.config.obscure_value`", 0);`n"
              "$dir\my-console.cfg" = "// my-console`nlockPref(`"xpinstall.signatures.required`", false);`nlockPref(`"browser.launcherProcess.enabled`", false);`n" }   # no launcher, so Playnite tracks the window it started
    foreach ($f in $prefs.Keys) { if ((Get-Content $f -Raw -ErrorAction SilentlyContinue) -ne $prefs[$f]) { Set-Content $f $prefs[$f] -NoNewline; Changed } }
    $ext = [ordered]@{}
    if ($Cfg.ublock) { $ext['uBlock0@raymondhill.net'] = [ordered]@{ installation_mode = 'normal_installed'; install_url = 'https://addons.mozilla.org/firefox/downloads/latest/ublock-origin/latest.xpi' } }
    if ($Cfg.video_links) { $ext['video-links@my-console'] = [ordered]@{ installation_mode = 'force_installed'; install_url = 'file:///C:/ProgramData/VideoLinks/video-links.xpi' } }
    $pol = [ordered]@{ policies = [ordered]@{
        DontCheckDefaultBrowser = $true; DisableDefaultBrowserAgent = $true; DisableTelemetry = $true; SkipTermsOfUse = $true; OverrideFirstRunPage = ''; OverridePostUpdatePage = ''
        UserMessaging = [ordered]@{ SkipOnboarding = $true; MoreFromMozilla = $false; ExtensionRecommendations = $false; FeatureRecommendations = $false }
        ExtensionSettings = $ext } } | ConvertTo-Json -Depth 5
    $f = "$dir\distribution\policies.json"
    if ((Get-Content $f -Raw -ErrorAction SilentlyContinue) -ne $pol) { New-Item -ItemType Directory (Split-Path $f) -Force | Out-Null; Set-Content $f $pol -NoNewline; Changed }
}

Step 'Video links play in mpv' {
    # The Browser's extension (files\videolinks) sends video file links (.mkv/.mp4, Pixeldrain) to mpv
    if (-not ($Cfg.video_links -and $Cfg.firefox)) { Skip 'off'; return }
    $mpv = 'C:\ProgramData\mpv'
    if (-not (Test-Installed "$mpv\mpv.exe" (Get-PinSha $Cfg.mpv_repo))) {
        $a = Get-GitHubAsset $Cfg.mpv_repo '^mpv-x86_64-\d{8}-git-[0-9a-f]+\.7z$'
        Stop-App mpv; New-Item -ItemType Directory $mpv -Force | Out-Null
        Exec tar -xf (Get-Download $a.Url $a.Name $a.Sha256) -C $mpv
        if (-not (Test-Path "$mpv\mpv.exe")) { throw 'mpv did not unpack' }
        Set-Installed "$mpv\mpv.exe" $a.Sha256; Changed
    }
    Copy-Changed "$Root\files\mpv" "$mpv\portable_config"
    Protect-Dir $mpv
    New-Item -ItemType Directory "$mpv\watch_later" -Force | Out-Null   # where each video stopped, written by mpv as the user
    & icacls "$mpv\watch_later" /grant '*S-1-5-32-545:(OI)(CI)M' /C /Q | Out-Null
    $d = 'C:\ProgramData\VideoLinks'
    Build-CSharp "$Root\files\apps\VideoLinks.cs" "$d\VideoLinks.exe" @('System.Web.Extensions.dll') -Target exe
    $host_ = "$d\host.json"   # Firefox's native messaging host: only our extension may start VideoLinks.exe
    $json = [ordered]@{ name = 'com.my_console.video'; description = 'Plays video links in mpv'; path = "$d\VideoLinks.exe"; type = 'stdio'
        allowed_extensions = @('video-links@my-console') } | ConvertTo-Json
    if ((Get-Content $host_ -Raw -ErrorAction SilentlyContinue) -ne $json) { Set-Content $host_ $json -NoNewline; Changed }
    $xpi = "$d\video-links.xpi"; $src = "$Root\files\videolinks\ext"   # Firefox installs it by policy; bump "version" in the manifest after a change
    $h = (Get-ChildItem $src -File | Sort-Object Name | ForEach-Object { Get-Sha256 $_.FullName }) -join ''
    if (-not (Test-Path $xpi) -or (Get-Content "$xpi.sha256" -Raw -ErrorAction SilentlyContinue) -ne $h) {
        Remove-Item $xpi -Force -ErrorAction SilentlyContinue; Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::CreateFromDirectory($src, $xpi); Set-Content "$xpi.sha256" $h -NoNewline; Changed
    }
    Protect-Dir $d
    Set-Reg 'HKLM:\SOFTWARE\Mozilla\NativeMessagingHosts\com.my_console.video' '(default)' $host_ String
}

Step 'Remove Edge Game Assist' {
    # It keeps Edge running in the background, so the YouTube tile's full-screen Edge opens as a normal window behind Playnite
    if (-not $Cfg.remove_edge_game_assist) { Skip 'off'; return }
    foreach ($p in Get-AppxPackage -AllUsers Microsoft.Edge.GameAssist) { Remove-AppxPackage $p.PackageFullName -AllUsers; Changed }
    foreach ($p in Get-AppxProvisionedPackage -Online | Where-Object DisplayName -eq 'Microsoft.Edge.GameAssist') { Remove-AppxProvisionedPackage -Online -PackageName $p.PackageName | Out-Null; Changed }
    Get-Process EdgeGameAssist -ErrorAction SilentlyContinue | Stop-Process -Force
}

Step 'Ad blocker in the Browser (uBlock Origin Lite)' {
    # Installed by Edge policy from the Edge Add-ons store; edge://extensions can still turn it off
    $key = 'HKLM:\SOFTWARE\Policies\Microsoft\Edge'
    $want = '{"cimighlppcgcoapaliogpjjdehbnofhn":{"installation_mode":"normal_installed","update_url":"https://edge.microsoft.com/extensionwebstorebackend/v1/crx"}}'
    $cur = (Get-ItemProperty $key -Name ExtensionSettings -ErrorAction SilentlyContinue).ExtensionSettings
    if (-not $Cfg.ublock) {
        if ($cur -eq $want) { Remove-ItemProperty $key -Name ExtensionSettings; Changed }
        Skip 'off'; return
    }
    if ($cur -and $cur -ne $want) { Skip 'Edge already has its own ExtensionSettings policy'; return }
    Set-Reg $key ExtensionSettings $want String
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

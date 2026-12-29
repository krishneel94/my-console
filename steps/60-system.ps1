# Remote access, sleep / wake, boot logo, Windows Update and Xbox mode.

Step 'RustDesk remote access' {
    if (-not $Cfg.rustdesk) { Skip 'off'; return }
    $exe = 'C:\Program Files\RustDesk\rustdesk.exe'
    if (-not (Test-Installed $exe (Get-PinSha $Cfg.rustdesk_repo))) {
        $a = Get-GitHubAsset $Cfg.rustdesk_repo '(?i)x86_64\.exe$'
        $fresh = -not (Test-Path $exe)
        Install-Exe (Get-Download $a.Url $a.Name $a.Sha256) '--silent-install'
        $t = 0; while (-not (Get-Service RustDesk -ErrorAction SilentlyContinue) -and $t -lt 60) { Start-Sleep 2; $t += 2 }
        if (-not (Get-Service RustDesk -ErrorAction SilentlyContinue)) { throw 'the RustDesk service did not appear' }
        Set-Installed $exe $a.Sha256
        if ($fresh -and -not $Unattended) {
            $pw = Read-Host 'RustDesk permanent password (Enter = one-time passwords only; not saved anywhere)' -AsSecureString
            $plain = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($pw))
            if ($plain) { & $exe --password $plain | Out-Null; Start-Sleep 2 }
        }
    }
    Set-Service RustDesk -StartupType Automatic; Start-Service RustDesk
    $id = ''; $t = 0
    while (-not $id -and $t -lt 30) { $id = (& $exe --get-id | Out-String).Trim(); if (-not $id) { Start-Sleep 2; $t += 2 } }
    "ID $id"
}

Step 'Game streaming (Sunshine, for Moonlight)' {
    # Play from a laptop, phone or handheld with Moonlight; the Desktop app streams whatever is on screen (Playnite)
    if (-not $Cfg.game_streaming) { Skip 'off'; return }
    $exe = 'C:\Program Files\Sunshine\sunshine.exe'
    if (-not (Test-Installed $exe (Get-PinSha $Cfg.sunshine_repo))) {
        $a = Get-GitHubAsset $Cfg.sunshine_repo '^Sunshine-Windows-AMD64-installer\.msi$'
        Install-Exe 'msiexec.exe' "/i `"$(Get-Download $a.Url $a.Name $a.Sha256)`" /qn /norestart"   # adds its service and firewall rules
        if (-not (Test-Path $exe)) { throw 'Sunshine did not install' }
        Set-Installed $exe $a.Sha256
    }
    $state = 'C:\Program Files\Sunshine\config\sunshine_state.json'
    if ((Get-Content $state -Raw -ErrorAction SilentlyContinue) -notmatch '"username"') {   # its web page, where Moonlight pairs
        $u = if ($Unattended) { '' } else { Read-Host 'Sunshine username for its web page (Enter = pick it later at https://localhost:47990)' }
        if ($u) {
            $pw = Read-Host 'Sunshine password (not saved by my-console)' -AsSecureString
            $plain = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($pw))
            if ($plain) { & $exe --creds $u $plain | Out-Null; Restart-Service SunshineService -ErrorAction SilentlyContinue; Changed }
        }
        else { Note 'Sunshine: open https://localhost:47990 on this PC once to pick its username and password.' }
    }
    if (-not (Get-Service ViGEmBus -ErrorAction SilentlyContinue)) {   # the virtual pad Moonlight's controller drives
        Install-Exe (Get-Download $Cfg.vigembus_url 'ViGEmBus_x64.exe' $Cfg.vigembus_sha256 -Signer 'Nefarius') '/quiet /norestart'
        $Run.Reboot = $true
    }
    $conf = 'C:\Program Files\Sunshine\config\sunshine.conf'
    $lines = @(Get-Content $conf -ErrorAction SilentlyContinue | Where-Object { $_ -notmatch '^\s*gamepad_driver\s*=' }) + 'gamepad_driver = vigembus'
    if ((Get-Content $conf -Raw -ErrorAction SilentlyContinue) -notmatch '(?m)^gamepad_driver = vigembus\s*$') { Set-Content $conf $lines; Restart-Service SunshineService -ErrorAction SilentlyContinue; Changed }
    if (-not $Cfg.tailscale) { return }
    # away from home: a private link between your devices, no ports opened on the router
    $ts = 'C:\Program Files\Tailscale\tailscale.exe'
    if (-not (Test-Installed $ts $Cfg.tailscale_sha256)) {
        $msi = Get-Download $Cfg.tailscale_url (Split-Path $Cfg.tailscale_url -Leaf) $Cfg.tailscale_sha256 -Signer 'Tailscale Inc'
        Install-Exe 'msiexec.exe' "/i `"$msi`" /qn /norestart TS_UNATTENDEDMODE=always TS_NOLAUNCH=1"
        Set-Installed $ts $Cfg.tailscale_sha256
    }
    if ((& $ts status 2>&1 | Out-String) -match 'Logged out|NeedsLogin') {   # keeps running with nobody signed in at the PC
        $url = [regex]::Match((& $ts up --unattended --timeout 10s 2>&1 | Out-String), 'https://login\.tailscale\.com/\S+').Value
        Note "Tailscale: open $(if ($url) { $url } else { 'the tray icon > Log in' }) on any device and sign in with the account your laptop's Tailscale uses."
    }
}

Step 'SSH access (key only)' {
    if (-not $Cfg.ssh_key) { Skip 'off'; return }
    if ((Get-WindowsCapability -Online -Name 'OpenSSH.Server*').State -ne 'Installed') { Add-WindowsCapability -Online -Name 'OpenSSH.Server~~~~0.0.1.0' | Out-Null; Changed }
    Set-Service sshd -StartupType Automatic; Start-Service sshd
    $fw = Get-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -ErrorAction SilentlyContinue
    if (-not $fw) { New-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -DisplayName 'OpenSSH Server (sshd)' -Direction Inbound -Protocol TCP -LocalPort 22 -Action Allow -Profile Private | Out-Null; Changed }
    elseif ("$($fw.Profile)" -ne 'Private') { Set-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -Profile Private; Changed }     # home network only
    # its own admin account: the console account has no password, which never works over the network
    $name = $Cfg.ssh_user
    if (-not (Get-LocalUser $name -ErrorAction SilentlyContinue)) {
        $bytes = New-Object byte[] 24; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
        $pw = ConvertTo-SecureString ([Convert]::ToBase64String($bytes) + 'aA1!') -AsPlainText -Force     # random, never shown: key login only
        New-LocalUser $name -Password $pw -PasswordNeverExpires -AccountNeverExpires -Description 'SSH admin (key login only)' | Out-Null; Changed
    }
    Add-ToAdmins $name
    Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon\SpecialAccounts\UserList' $name 0      # not on the sign-in screen
    $keys = "$env:ProgramData\ssh\administrators_authorized_keys"
    if (-not ((Test-Path $keys) -and (Select-String -Path $keys -Pattern $Cfg.ssh_key.Trim() -SimpleMatch -Quiet))) { Add-Content $keys $Cfg.ssh_key.Trim() -Encoding Ascii; Changed }
    & icacls $keys /inheritance:r /grant '*S-1-5-32-544:F' /grant '*S-1-5-18:F' /C /Q | Out-Null
    $conf = "$env:ProgramData\ssh\sshd_config"
    if ((Get-Content $conf -Raw) -notmatch '(?m)^PasswordAuthentication no') {
        Set-Content $conf (@('PasswordAuthentication no') + (Get-Content $conf)) -Encoding Ascii; Restart-Service sshd; Changed
    }
    if ((Get-NetConnectionProfile | Select-Object -First 1).NetworkCategory -eq 'Public') { Note 'The network is set to Public, so SSH is blocked: switch it to Private in Settings > Network.' }
    "ssh $name@$env:COMPUTERNAME"
}

Step 'Sleep and Wake-on-LAN' {
    if (-not $Cfg.sleep) { Skip 'off'; return }
    $ac = { param($sub, $setting) [Convert]::ToInt32((((powercfg /q SCHEME_CURRENT $sub $setting | Select-String 'Current AC') -split ':')[1].Trim()), 16) }
    # applied when sleep_minutes changes, so a time picked later in Windows or the Power tile stays
    $stamp = "$Data\sleep_minutes.applied"
    if ((Get-Content $stamp -ErrorAction SilentlyContinue) -ne "$($Cfg.sleep_minutes)") { Exec powercfg /change standby-timeout-ac $Cfg.sleep_minutes | Out-Null; Set-Content $stamp $Cfg.sleep_minutes; Changed }
    # Windows ends the screensaver when it turns the display off, so the display timer must not beat it
    if ((& $ac SUB_VIDEO VIDEOIDLE) -ne $Cfg.display_off_minutes * 60) { Exec powercfg /change monitor-timeout-ac $Cfg.display_off_minutes | Out-Null; Changed }
    # wake from a phone app (magic packet only, so ordinary network traffic doesn't wake it)
    $macs = @()
    foreach ($a in Get-NetAdapter -Physical | Where-Object { $_.Status -eq 'Up' -and $_.MediaType -eq '802.3' }) {
        $pm = Get-NetAdapterPowerManagement -Name $a.Name
        if ($pm.WakeOnMagicPacket -ne 'Enabled' -or $pm.WakeOnPattern -ne 'Disabled') {
            Set-NetAdapterPowerManagement -Name $a.Name -WakeOnMagicPacket Enabled -WakeOnPattern Disabled; Changed
        }
        $macs += $a.MacAddress
    }
    if ($macs) { "Wake-on-LAN: $($macs -join ', ')" }
}

Step 'SmartScreen for downloaded apps' {
    if ($Cfg.smartscreen) { Skip 'on (Windows default)'; return }
    Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer' SmartScreenEnabled 'Off' 'String'   # still a switch in Windows Security
}

Step 'TV turns on with the PC' {
    if (-not $Cfg.tv_mac) { Skip 'no tv_mac'; return }
    if ($Cfg.tv_mac -notmatch '^([0-9A-Fa-f]{2}[:-]?){5}[0-9A-Fa-f]{2}$') { throw "tv_mac '$($Cfg.tv_mac)' is not a MAC address" }
    $d = 'C:\ProgramData\TvWake'
    Protect-Dir $d
    Copy-Changed "$Root\files\apps\tv-wake.ps1" "$d\tv-wake.ps1"
    if ((Get-Content "$d\tv-mac.txt" -Raw -ErrorAction SilentlyContinue) -ne $Cfg.tv_mac) { Set-Content "$d\tv-mac.txt" $Cfg.tv_mac -NoNewline; Changed }
    $resume = New-CimInstance -CimClass (Get-CimClass -Namespace Root/Microsoft/Windows/TaskScheduler -ClassName MSFT_TaskEventTrigger) -ClientOnly
    $resume.Enabled = $true
    $resume.Subscription = '<QueryList><Query Id="0" Path="System"><Select Path="System">*[System[Provider[@Name=''Microsoft-Windows-Power-Troubleshooter''] and EventID=1]]</Select></Query></QueryList>'
    Set-SystemTask 'TV Wake' "$d\tv-wake.ps1" @((New-ScheduledTaskTrigger -AtStartup), $resume) 2
}

Step 'Boot logo (HackBGRT)' {
    if (-not ($Cfg.boot_logo -and (Test-Path "$Data\assets\bootlogo.png"))) { Skip 'no boot logo'; return }
    $d = 'C:\ProgramData\HackBGRT'
    $stamp = Get-Sha256 "$Data\assets\bootlogo.png"
    if ((Test-Path "$d\splash.bmp") -and -not (Test-Path "$d\installed.sha256")) { Set-Content "$d\installed.sha256" $stamp }   # installed before stamps
    if ((Get-Content "$d\installed.sha256" -ErrorAction SilentlyContinue) -ne $stamp) {
        if (Confirm-SecureBootUEFI -ErrorAction SilentlyContinue) { throw 'Secure Boot is on: turn it off in the BIOS for a custom boot logo' }
        if ((Get-BitLockerVolume -MountPoint C: -ErrorAction SilentlyContinue).ProtectionStatus -eq 'On') { throw 'BitLocker is on: no custom boot logo' }
        Add-Type -AssemblyName System.Drawing
        $zip = Get-Download $Cfg.hackbgrt_url 'HackBGRT.zip' $Cfg.hackbgrt_sha256
        Remove-Item $d, "$Cache\hackbgrt" -Recurse -Force -ErrorAction SilentlyContinue
        Expand-Archive $zip "$Cache\hackbgrt" -Force
        Move-Item (Get-ChildItem "$Cache\hackbgrt" -Directory | Select-Object -First 1).FullName $d
        Protect-Dir $d
        $src = [Drawing.Image]::FromFile("$Data\assets\bootlogo.png"); $w = $Cfg.boot_logo_width; $h = [int]($src.Height * $w / $src.Width)
        $bmp = New-Object Drawing.Bitmap $w, $h, ([Drawing.Imaging.PixelFormat]::Format24bppRgb)
        $g = [Drawing.Graphics]::FromImage($bmp); $g.Clear([Drawing.Color]::Black); $g.InterpolationMode = 'HighQualityBicubic'
        $g.DrawImage($src, 0, 0, $w, $h); $g.Dispose(); $src.Dispose()
        $bmp.Save("$d\splash.bmp", [Drawing.Imaging.ImageFormat]::Bmp); $bmp.Dispose()
        Push-Location $d
        try { $o = & .\setup.exe batch install skip-shim enable-bcdedit 2>&1 | Out-String } finally { Pop-Location }
        if ($o -notmatch "Completed action 'enable-bcdedit' successfully") { throw "HackBGRT: $o" }
        Set-Content "$d\installed.sha256" $stamp; Changed
    }
    # Some boards (ASUS Pro B550M-C) put Windows Boot Manager back in front at every boot: then it needs the BIOS
    $id = ((bcdedit /enum firmware | Out-String) -split "`r?`n`r?`n" | Where-Object { $_ -match 'HackBGRT' } | ForEach-Object { if ($_ -match 'identifier\s+(\{[^}]+\})') { $Matches[1] } }) | Select-Object -First 1
    $first = (bcdedit /enum '{fwbootmgr}' | Select-String '\{[0-9a-f-]{36}\}|\{bootmgr\}' | Select-Object -Skip 1 -First 1).Matches.Value
    if ($id -and $first -ne $id) {
        Exec bcdedit /set '{fwbootmgr}' displayorder $id /addfirst | Out-Null; Changed
        Note 'If the board logo still shows at boot: BIOS > Boot Option #1 = HackBGRT, and Boot Logo Display = Disabled.'
    }
}

Step 'Windows Update off' {
    if (-not $Cfg.block_windows_updates) { Skip 'off'; return }
    if ((Get-Service wuauserv).StartType -eq 'Disabled') { return }
    Expand-Archive (Get-Download $Cfg.wub_url 'wub.zip' $Cfg.wub_sha256 'Mozilla/5.0') "$Cache\wub" -Force
    Start-Process (Get-ChildItem "$Cache\wub" -Recurse -Filter Wub_x64.exe | Select-Object -First 1).FullName -ArgumentList '/D', '/P' -Wait
    if ((Get-Service wuauserv).StartType -ne 'Disabled') { throw 'Windows Update is still on' }
    Changed
}

Step 'Xbox mode (ViVeTool)' {
    if (-not $Cfg.xbox_mode) { Skip 'off'; return }
    $build = [Environment]::OSVersion.Version.Build; $ubr = [int](Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').UBR
    if ($build -lt 26200 -or ($build -eq 26200 -and $ubr -lt 8457)) { Skip "needs Windows build 26200.8457 or newer (this is $build.$ubr)"; return }
    $ids = $Cfg.xbox_mode_feature_ids -join ','
    Expand-Archive (Get-Download $Cfg.vivetool_url 'vivetool.zip' $Cfg.vivetool_sha256) "$Cache\vivetool" -Force
    $vt = "$Cache\vivetool\ViVeTool.exe"
    if (([regex]::Matches((& $vt /query "/id:$ids" | Out-String), 'State\s*:\s*Enabled')).Count -ge $Cfg.xbox_mode_feature_ids.Count) { return }
    Exec $vt /enable "/id:$ids" | Out-Null
    Changed; 'on after a restart: Settings > Gaming > Xbox mode'
}

Step 'Drive health check (daily)' {
    $d = 'C:\ProgramData\Drives'
    Protect-Dir $d
    Copy-Changed "$Root\files\apps\drive-health.ps1" "$d\drive-health.ps1"
    Build-CSharp "$Root\files\apps\Drives.cs" "$d\Drives.exe" ('System.Windows.Forms.dll', 'System.Drawing.dll', 'System.Web.Extensions.dll')
    Set-SystemTask 'Drive Health' "$d\drive-health.ps1" @((New-ScheduledTaskTrigger -AtStartup), (New-ScheduledTaskTrigger -Daily -At 4:30am)) 5
    if (-not (Test-Path "$d\drives.json")) { Start-ScheduledTask 'Drive Health' }
}

Step 'Console status tile' {
    $d = 'C:\ProgramData\Status'
    Protect-Dir $d
    Build-CSharp "$Root\files\apps\Status.cs" "$d\Status.exe" ('System.Windows.Forms.dll', 'System.Drawing.dll', 'System.Management.dll', 'System.ServiceProcess.dll')
}

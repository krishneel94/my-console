# Console-style sign-in and look for the user: automatic sign-in with no password, boot intro, Playnite fullscreen
# as the shell (Explorer starts behind it), Selene's tabs, profile name, theme and sounds, auto-hidden taskbar, black desktop,
# no desktop icons, quiet sign-in screen and only the startup apps a TV needs.
$intro = 'C:\ProgramData\ConsoleIntro'
$pnExe = "$Local\Playnite\Playnite.DesktopApp.exe"

Step 'Console account is an administrator' {
    if (-not $Cfg.console_admin) { Skip 'off'; return }
    Add-ToAdmins $User.Name
}

Step 'Sign in automatically, no password' {
    if (-not $Cfg.autologon) { Skip 'off'; return }
    $u = Get-LocalUser -Name $User.Name -ErrorAction SilentlyContinue
    if (-not $u) { throw "$($User.Name) is not a local account (Microsoft accounts can't sign in without a password)" }
    if ($u.PasswordRequired) {
        Add-Type -AssemblyName System.DirectoryServices.AccountManagement
        $ctx = New-Object System.DirectoryServices.AccountManagement.PrincipalContext([System.DirectoryServices.AccountManagement.ContextType]::Machine)
        $p = [System.DirectoryServices.AccountManagement.UserPrincipal]::FindByIdentity($ctx, $User.Name)
        $p.SetPassword(''); $p.PasswordNotRequired = $true; $p.Save(); Changed
    }
    Set-Reg 'HKLM:\SYSTEM\CurrentControlSet\Control\Lsa' LimitBlankPasswordUse 1     # a blank password only works at the PC itself
    $wl = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
    Set-Reg $wl AutoAdminLogon '1' String
    Set-Reg $wl DefaultUserName $User.Name String
    Set-Reg $wl DefaultDomainName $env:COMPUTERNAME String
    if ($null -ne (Get-ItemProperty $wl).DefaultPassword) { Remove-ItemProperty $wl -Name DefaultPassword; Changed }
    Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device' DevicePasswordLessBuildVersion 0
    # no sign-in screen after sleep either: waking goes straight back to Playnite
    if ((powercfg /qh SCHEME_CURRENT SUB_NONE CONSOLELOCK | Select-String 'Current AC') -notmatch '0x00000000$') {
        Exec powercfg /setacvalueindex SCHEME_CURRENT SUB_NONE CONSOLELOCK 0; Exec powercfg /setactive SCHEME_CURRENT; Changed
    }
}

Step 'Boot into Playnite (intro, Explorer behind it)' {
    if (-not ($Cfg.console_shell -and (Test-Path $pnExe))) { Skip 'off or no Playnite'; return }
    $fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    Protect-Dir $intro
    Build-CSharp "$Root\files\apps\ConsoleIntro.cs" "$intro\ConsoleIntro.exe" 'PresentationFramework.dll', 'PresentationCore.dll', 'WindowsBase.dll', 'System.Xaml.dll' -Extra "/lib:$fw\WPF"
    if ($Cfg.intro -and (Test-Path "$Data\assets\intro.frames")) { Copy-Changed "$Data\assets\intro.frames" "$intro\intro.frames" }
    elseif (Test-Path "$intro\intro.frames") { Remove-Item "$intro\intro.frames"; Changed }
    $flags = @(if ($Cfg.horizontal_layout) { '--playnite-horizontal' }) + '--start-explorer'
    $shell = "`"$intro\ConsoleIntro.exe`" $($flags -join ' ') `"$pnExe`""
    Use-UserHive { param($U) Set-Reg "$U\Software\Microsoft\Windows NT\CurrentVersion\Winlogon" Shell $shell String }
    Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon' Shell 'explorer.exe' String   # other accounts, Store apps
}

# Selene: tabs, profile name and moving an old Solaris setup over (files\apps\before-playnite.ps1). Playnite saves over
# these files while it runs, so ConsoleIntro applies them before it starts Playnite at sign-in.
Step 'Selene settings' {
    if (-not (Test-Path $pnExe)) { Skip 'no Playnite'; return }
    Protect-Dir $intro
    Copy-Changed "$Root\files\apps\before-playnite.ps1" "$intro\before-playnite.ps1"
    $name = "$intro\console-name.txt"
    # settings from a private folder (a reinstall): Selene's first-run profile steps are skipped and the profile made for you
    $restore = "$intro\restore-profile"   # used once by before-playnite.ps1 (updates run without the private folder)
    if ($settingsFile -like "$Private\*" -and -not (Test-Path $restore)) { Set-Content $restore ''; Changed }
    if ($Cfg.console_name -and (Get-Content $name -Encoding UTF8 -ErrorAction SilentlyContinue) -ne $Cfg.console_name) { [IO.File]::WriteAllText($name, $Cfg.console_name); Changed }
    elseif (-not $Cfg.console_name -and (Test-Path $name)) { Remove-Item $name; Changed }
    if (Get-Process Playnite.FullscreenApp, Playnite.DesktopApp -ErrorAction SilentlyContinue) { return 'applies at the next sign-in' }
    & "$intro\before-playnite.ps1" -Roaming $Roaming
}

# Menu sounds for moving, selecting and going back: my-console's own (tools\make-sounds.py), or your pack from
# assets\sounds or menu_sounds (a folder, or an https link to a .zip) with files named like Playnite's
Step 'Selene sounds' {
    $audio = "$Roaming\Playnite\Themes\Fullscreen\Selene_a98e0027-fa6a-4f5e-a087-bad8d69f2443\Audio"
    if (-not (Test-Path $audio)) { Skip 'Selene is not installed'; return }
    $src = "$Root\files\playnite\sounds"
    if (Test-Path "$Data\assets\sounds") { $src = "$Data\assets\sounds" }
    elseif ($Cfg.menu_sounds -match '^https://') {
        $zip = Get-Download $Cfg.menu_sounds 'menu-sounds.zip'
        $src = "$Cache\menu-sounds"; Remove-Item $src -Recurse -Force -ErrorAction SilentlyContinue
        Expand-Archive $zip $src -Force
    }
    elseif ($Cfg.menu_sounds) { $src = $Cfg.menu_sounds }
    $names = 'navigation', 'activation', 'CloseAdditionalView'
    $found = @(Get-ChildItem $src -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.BaseName -in $names -and $_.Extension -in '.wav', '.ogg', '.mp3', '.flac' })
    if (-not $found) { throw "no navigation, activation or CloseAdditionalView sound in $src" }
    foreach ($f in $found) {
        Get-ChildItem $audio -File | Where-Object { $_.BaseName -eq $f.BaseName -and $_.Extension -ne $f.Extension } | Remove-Item
        Copy-Changed $f.FullName "$audio\$($f.Name)"
    }
}

Step 'Quiet sign-in screen' {
    Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' DisableStatusMessages 1
    Set-Reg 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' DisableLogonBackgroundImage 1
    Set-Reg 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' EnableFirstLogonAnimation 0
}

Step 'Console desktop and startup apps' {
    if (-not $Cfg.console_desktop) { Skip 'off'; return }
    $off = [byte[]](3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)
    $disable = { param($key, $n)
        if (-not (Test-Path $key)) { New-Item $key -Force | Out-Null }
        $cur = (Get-ItemProperty $key -Name $n -ErrorAction SilentlyContinue).$n
        if (-not $cur -or $cur[0] -ne 3) { Set-ItemProperty $key -Name $n -Value $off -Type Binary; Changed }
    }
    Use-UserHive { param($U)
        $approved = "$U\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved"
        $run = @((Get-ItemProperty "$U\Software\Microsoft\Windows\CurrentVersion\Run" -ErrorAction SilentlyContinue).PSObject.Properties.Name)
        $want = @($Cfg.startup_disable_run) + @($run | Where-Object { $n = $_; @($Cfg.startup_disable_run_prefix | Where-Object { $n -like "$_*" }) })
        foreach ($n in $want | Where-Object { $run -contains $_ }) { & $disable "$approved\Run" $n }
        foreach ($n in $Cfg.startup_disable_folder) { & $disable "$approved\StartupFolder" $n }
        $sr = "$U\Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3"      # taskbar auto-hide: byte 8 = 3
        $v = (Get-ItemProperty $sr -ErrorAction SilentlyContinue).Settings
        if ($v -and $v[8] -ne 3) { $v[8] = 3; Set-ItemProperty $sr -Name Settings -Value $v; Changed }
        Set-Reg "$U\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" HideIcons 1
        # black desktop: Explorer starts while Playnite is still loading
        Set-Reg "$U\Control Panel\Colors" Background '0 0 0' String
        Set-Reg "$U\Control Panel\Desktop" Wallpaper '' String
        Set-Reg "$U\Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers" BackgroundType 1
        foreach ($e in 'DeviceConnect', 'DeviceDisconnect', 'DeviceFail') {   # no Windows chime each time a controller connects or drops
            Set-Reg "$U\AppEvents\Schemes\Apps\.Default\$e\.Current" '(default)' '' String
        }
    }
    foreach ($n in $Cfg.startup_disable_common) { & $disable 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder' $n }
    foreach ($pat in $Cfg.startup_disable_tasks) {
        Get-ScheduledTask -TaskName $pat -ErrorAction SilentlyContinue | Where-Object State -ne 'Disabled' | ForEach-Object { Disable-ScheduledTask -InputObject $_ | Out-Null; Changed }
    }
    # DS4Windows shows its window over Playnite when it starts with the desktop: start it 20 s later, minimized
    $ds4 = 'C:\Program Files\DS4Windows\DS4Windows.exe'
    if (Test-Path $ds4) {
        Set-LogonTask 'DS4Windows' "$env:WINDIR\System32\conhost.exe" "--headless powershell -NoProfile -ExecutionPolicy Bypass -File `"$Root\files\apps\ds4start.ps1`" `"$ds4`"" 20 -Highest
    }
}

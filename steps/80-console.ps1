# Console-style sign-in and look for the user: automatic sign-in with no password, boot intro, Playnite fullscreen
# as the shell (Explorer starts behind it), Selene's tabs, profile name and sounds, auto-hidden taskbar, black desktop,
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

Step 'Selene tabs and profile name' {
    $dir = "$Roaming\Playnite\ExtensionsData\cd424c29-97f4-4dd0-aa66-4d8e01cc8724"   # Selene Core's data
    if (-not (Test-Path "$Roaming\Playnite\Extensions\SeleneCore_cd424c29-97f4-4dd0-aa66-4d8e01cc8724")) { Skip 'Selene is not installed'; return }
    if (Get-Process Playnite.FullscreenApp, Playnite.DesktopApp -ErrorAction SilentlyContinue) { Skip 'Playnite is running (Selene saves over these files)'; return }
    $utf8 = New-Object Text.UTF8Encoding $false; New-Item -ItemType Directory $dir -Force | Out-Null
    # the console's rows (Games, Media, Utilities) as Selene's tabs, unless chosen otherwise in Selene
    $c = if (Test-Path "$dir\config.json") { Get-Content "$dir\config.json" -Raw | ConvertFrom-Json } else { [pscustomobject]@{ Values = [pscustomobject]@{} } }
    if (-not $c.Values.filtertabs) { $c.Values | Add-Member filtertabs 'playnite' -Force; [IO.File]::WriteAllText("$dir\config.json", ($c | ConvertTo-Json -Depth 10), $utf8); Changed }
    # the profile name from settings: Selene's on-screen keyboard has no "&"
    $p = if ($Cfg.console_name -and (Test-Path "$dir\profiles.json")) { Get-Content "$dir\profiles.json" -Raw | ConvertFrom-Json }
    if ($p -and @($p.Profiles).Count -eq 1 -and $p.Profiles[0].Name -ne $Cfg.console_name) {
        $p.Profiles[0].Name = $Cfg.console_name; [IO.File]::WriteAllText("$dir\profiles.json", ($p | ConvertTo-Json -Depth 10), $utf8); Changed
    }
}

Step 'Selene sounds' {
    $audio = "$Roaming\Playnite\Themes\Fullscreen\Selene_a98e0027-fa6a-4f5e-a087-bad8d69f2443\Audio"
    if (-not (Test-Path $audio)) { Skip 'Selene is not installed'; return }
    Copy-Changed "$Root\files\playnite\sounds" $audio   # soft ticks for moving, selecting and going back (Kenney, CC0)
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

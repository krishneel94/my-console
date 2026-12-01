# Controllers. PlayStation / Switch pads: ViGEmBus + HidHide (latest), DS4Windows (snapshot copy or latest release)
# turning them into an Xbox pad, HidHide hiding the real one from games. Xbox (XInput) pads need none of that.
# JoyXoff and its profiles come from the snapshot only (it's a paid app), as do its logon tasks.
$hidhideCli = 'C:\Program Files\Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe'
$ds4Dir = 'C:\Program Files\DS4Windows'
$ds4Exe = "$ds4Dir\DS4Windows.exe"
$xinput = $Cfg.controller -eq 'xbox'

Step '.NET Desktop Runtime (DS4Windows)' {
    if ($xinput) { Skip 'Xbox controller: not needed'; return }
    $major = if ($M -and $M.ds4 -and $M.ds4.dotnetDesktop) { $M.ds4.dotnetDesktop.Split('.')[0] } else { '8' }
    if (Get-ChildItem 'C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App' -Directory -Filter "$major.*" -ErrorAction SilentlyContinue) { return }
    Install-Exe (Get-Download "https://aka.ms/dotnet/$major.0/windowsdesktop-runtime-win-x64.exe" "windowsdesktop-runtime-$major-x64.exe" -Signer 'Microsoft Corporation') '/install /quiet /norestart'
}

Step 'ViGEmBus (virtual controller driver)' {
    if ($xinput) { Skip 'Xbox controller: not needed'; return }
    if (Test-Path "$env:WINDIR\System32\drivers\ViGEmBus.sys") { return }
    $a = Get-GitHubAsset $Cfg.vigembus_repo '(?i)x64.*\.exe$'
    Install-Exe (Get-Download $a.Url $a.Name $a.Sha256 -Signer 'Nefarius') '/quiet /norestart'
}

Step 'HidHide (hides the real controller from games)' {
    if ($xinput) { Skip 'Xbox controller: not needed'; return }
    if (Test-Path $hidhideCli) { return }
    $a = Get-GitHubAsset $Cfg.hidhide_repo '(?i)x64.*\.exe$'
    Install-Exe (Get-Download $a.Url $a.Name $a.Sha256 -Signer 'Nefarius') '/quiet /norestart'
    $Run.Reboot = $true
}

Step 'Controller drivers from the snapshot' {
    if (-not ($M -and $M.drivers)) { Skip 'none in the snapshot'; return }
    foreach ($d in @($M.drivers)) {
        foreach ($inf in Get-ChildItem "$Snap\drivers\$($d.folder)" -Filter *.inf) {
            $o = & pnputil /add-driver $inf.FullName /install 2>&1 | Out-String
            if ($LASTEXITCODE -eq 3010) { $Run.Reboot = $true } elseif ($LASTEXITCODE -notin 0, 259) { throw "pnputil $($inf.Name): $o" }
            if ($o -match 'Added driver packages:\s*[1-9]|added successfully') { Changed }
        }
    }
}

Step 'DS4Windows' {
    if ($xinput) { Skip 'Xbox controller: not needed'; return }
    if ($M -and $M.ds4) {
        if ($Restore -or -not (Test-Path $ds4Exe)) { Stop-App DS4Windows; Copy-Changed "$Snap\DS4Windows\program" $ds4Dir }
        if ($Restore -and $M.ds4.hasAppData) { Copy-Changed "$Snap\DS4Windows\appdata" "$Roaming\DS4Windows" }
        return
    }
    if (-not (Test-Path $ds4Exe)) {
        $a = Get-GitHubAsset $Cfg.ds4windows_repo '(?i)_x64\.zip$'
        $zip = Get-Download $a.Url $a.Name $a.Sha256
        $tmp = "$Cache\ds4windows"; Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
        Expand-Archive $zip $tmp -Force
        Copy-Changed (Split-Path (Get-ChildItem $tmp -Recurse -Filter DS4Windows.exe | Select-Object -First 1).FullName) $ds4Dir
        "installed $($a.Version)"
    }
    # starter settings, so the first start doesn't ask where to keep them
    if (-not (Test-Path "$Roaming\DS4Windows\Profiles.xml")) {
        Copy-Changed "$Root\files\ds4windows\Profiles.xml" "$Roaming\DS4Windows\Profiles.xml"
        & icacls "$Roaming\DS4Windows" /setowner $User.Account /T /C /Q | Out-Null
    }
}

Step 'HidHide: allow DS4Windows, hide the controllers' {
    if ($xinput) { Skip 'Xbox controller: not needed'; return }
    if (-not (Test-Path $hidhideCli)) { Skip 'HidHide needs a restart first'; return }
    $apps = @($ds4Exe)
    if ($M -and $M.hidhide) { $apps += @($M.hidhide.apps | ForEach-Object { From-Snapshot $_ } | Where-Object { $_ -notlike '*DS4Windows.exe' }) }
    $have = (& $hidhideCli --app-list) -join "`n"
    foreach ($a in $apps | Select-Object -Unique) {
        if ((Test-Path $a) -and $have -notmatch [regex]::Escape($a)) {
            $j = Start-Job { & $using:hidhideCli --app-reg $using:a }; if (-not (Wait-Job $j -Timeout 20)) { Stop-Job $j }; Changed
        }
    }
    # Sony and Nintendo pads (or the models hidden on the snapshot PC): DS4Windows reads them, games see its virtual pad.
    # A pad gets a new device ID when it is paired again, so a task hides new ones at startup and when Windows adds a device.
    $list = "$Data\hidhide.txt"
    if ($M -and $M.hidhide -and $M.hidhide.vidPids) { $v = @($M.hidhide.vidPids) -join "`r`n"; if ((Get-Content $list -Raw -ErrorAction SilentlyContinue) -ne "$v`r`n") { Set-Content $list $v; Changed } }
    $sync = "$Root\files\apps\hidhide-sync.ps1"
    if (& powershell -NoProfile -ExecutionPolicy Bypass -File $sync) { Changed }
    $added = New-CimInstance -CimClass (Get-CimClass -Namespace Root/Microsoft/Windows/TaskScheduler -ClassName MSFT_TaskEventTrigger) -ClientOnly
    $added.Enabled = $true
    $added.Subscription = '<QueryList><Query Id="0" Path="Microsoft-Windows-Kernel-PnP/Configuration"><Select Path="Microsoft-Windows-Kernel-PnP/Configuration">*[System[EventID=400]]</Select></Query></QueryList>'
    Set-SystemTask 'HidHide New Controllers' $sync @((New-ScheduledTaskTrigger -AtStartup), $added) 2
    if (-not (& $hidhideCli --dev-list)) { Note 'No controller was connected, so HidHide hides nothing yet: connect it (Bluetooth or USB) and it is hidden automatically.' }
}

Step 'JoyXoff (from the snapshot)' {
    if (-not ($M -and $M.joyxoff)) { Skip 'not in the snapshot'; return }
    $jx = $M.joyxoff
    if (-not (Get-Service JoyXoffSvc -ErrorAction SilentlyContinue)) {
        if ($jx.installer -and $jx.installerArgs) { Install-Exe 'msiexec.exe' "/i `"$Snap\installers\$($jx.installer)`" $($jx.installerArgs)" }
        else {
            Copy-Changed "$Snap\Joyxoff\program" $jx.programDir
            foreach ($r in Get-ChildItem "$Snap\reg" -Filter *.reg -ErrorAction SilentlyContinue) { & reg import $r.FullName 2>&1 | Out-Null }
            if ($jx.service) { New-Service -Name $jx.service.name -DisplayName $jx.service.displayName -BinaryPathName $jx.service.pathName -StartupType Automatic | Out-Null }
            Changed
        }
    }
    if ($Restore) {
        Stop-Service JoyXoffSvc -Force -ErrorAction SilentlyContinue; Stop-App Joyxoff
        $dst = "$env:ProgramData\Joyxoff"
        if (Test-Path $dst) { $bak = "$dst\backup-$(Get-Date -Format yyyyMMdd-HHmmss)"; New-Item -ItemType Directory $bak | Out-Null; Get-ChildItem $dst -File | Copy-Item -Destination $bak }
        Copy-Changed "$Snap\Joyxoff\data" $dst
    }
    Set-Service JoyXoffSvc -StartupType Automatic; Start-Service JoyXoffSvc
}

Step 'Logon tasks from the snapshot' {
    if (-not ($M -and $M.tasks)) { Skip 'none in the snapshot'; return }
    foreach ($t in @($M.tasks)) {
        foreach ($s in @($t.scripts)) {
            $dest = From-Snapshot $s.path
            $body = (Get-Content "$Snap\tasks\scripts\$($s.stored)" -Raw).Replace($M.profileDir, $User.Profile)
            if (-not (Test-Path $dest) -or (Get-Content $dest -Raw) -ne $body) { New-Item -ItemType Directory (Split-Path $dest) -Force | Out-Null; [IO.File]::WriteAllText($dest, $body); Changed }
        }
        [xml]$x = (Get-Content "$Snap\tasks\$($t.file)" -Raw).Replace($M.profileDir, $User.Profile)
        $ns = New-Object Xml.XmlNamespaceManager $x.NameTable; $ns.AddNamespace('t', $x.DocumentElement.NamespaceURI)
        foreach ($n in $x.SelectNodes('//t:Principals/t:Principal/t:UserId', $ns)) { $n.InnerText = $User.Sid }
        foreach ($n in $x.SelectNodes('//t:Triggers/*/t:UserId', $ns)) { $n.InnerText = $User.Account }
        foreach ($n in @($x.SelectNodes('//t:RegistrationInfo/t:Author', $ns))) { $n.InnerText = $User.Account }
        # DS4Windows has its own delayed task (steps\90-desktop.ps1)
        foreach ($n in @($x.SelectNodes('//t:Actions/t:Exec[contains(t:Command, "DS4Windows.exe")]', $ns))) { [void]$n.ParentNode.RemoveChild($n) }
        if (-not $x.SelectSingleNode('//t:Actions/t:Exec', $ns)) { continue }
        $cur = Get-ScheduledTask -TaskName $t.name -TaskPath $t.path -ErrorAction SilentlyContinue
        if (-not $cur -or @($cur.Actions).Count -ne @($x.SelectNodes('//t:Actions/t:Exec', $ns)).Count) {
            Register-ScheduledTask -Xml $x.OuterXml -TaskName $t.name -TaskPath $t.path -Force | Out-Null; Changed
        }
        $t.name
    }
}

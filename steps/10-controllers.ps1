# Controllers. PlayStation pads: DS4Windows turns them into an Xbox pad through its VIIPER virtual-USB driver, and HidHide
# hides the real one from games. Xbox (XInput) pads need none of that.
# JoyXoff (free) maps the pad to mouse and keyboard in apps; its profiles are in files\joyxoff.
$hidhideCli = 'C:\Program Files\Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe'
$ds4Dir = 'C:\Program Files\DS4Windows'
$ds4Exe = "$ds4Dir\DS4Windows.exe"
$xinput = $Cfg.controller -eq 'xbox'
$jxExe = "${env:ProgramFiles(x86)}\Joyxoff\Joyxoff.exe"

Step '.NET Desktop Runtime (DS4Windows from a snapshot)' {
    # the installed DS4Windows brings its own; a copy taken from another PC may not
    if ($xinput -or -not ($M -and $M.ds4)) { Skip 'not needed'; return }
    $major = if ($M -and $M.ds4 -and $M.ds4.dotnetDesktop) { $M.ds4.dotnetDesktop.Split('.')[0] } else { '8' }
    if (Get-ChildItem 'C:\Program Files\dotnet\shared\Microsoft.WindowsDesktop.App' -Directory -Filter "$major.*" -ErrorAction SilentlyContinue) { return }
    Install-Exe (Get-Download "https://aka.ms/dotnet/$major.0/windowsdesktop-runtime-win-x64.exe" "windowsdesktop-runtime-$major-x64.exe" -Signer 'Microsoft Corporation') '/install /quiet /norestart'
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
    if (-not (Test-Installed "$ds4Dir\VIIPER\viiper.exe" (Get-PinSha $Cfg.ds4windows_repo))) {   # also an older DS4Windows without VIIPER
        $a = Get-GitHubAsset $Cfg.ds4windows_repo '^DS4Windows_[\d.]+_Setup_x64\.exe$'
        Stop-App DS4Windows
        Install-Exe (Get-Download $a.Url $a.Name $a.Sha256) '/quiet /norestart'   # also installs VIIPER's USB driver (usbip-win2)
        # it adds its own startup tasks, but the DS4Windows task (80-console) starts it minimized and it starts VIIPER;
        # a VIIPER left running by the installer rejects DS4Windows' handshake
        foreach ($t in 'RunDS4Windows', 'RunVIIPER') { Disable-ScheduledTask $t -ErrorAction SilentlyContinue | Out-Null }
        Stop-App DS4Windows, viiper
        Set-Installed "$ds4Dir\VIIPER\viiper.exe" $a.Sha256
        "installed $($a.Version)"
    }
    # starter settings and the Default profile (Mute = Alt+F4, PS = F24 for ConsolePad's app switcher, touchpad swipes = volume), copied
    # once so the first start doesn't ask where to keep them (it looks for Auto Profiles.xml); DS4Windows owns them after that
    foreach ($f in 'Profiles.xml', 'Actions.xml', 'Auto Profiles.xml', 'Profiles\Default.xml') {
        if (Test-Path "$Roaming\DS4Windows\$f") { continue }
        New-Item -ItemType Directory (Split-Path "$Roaming\DS4Windows\$f") -Force | Out-Null
        Copy-Item "$Root\files\ds4windows\$f" "$Roaming\DS4Windows\$f"
        & icacls "$Roaming\DS4Windows" /setowner $User.Account /T /C /Q | Out-Null; Changed
    }
    # the pads' battery badge in Playnite reads DS4Windows' DSU server (this PC only); DS4Windows saves its settings
    # on exit, so it has to be closed to switch the server on
    $cfg = "$Roaming\DS4Windows\Profiles.xml"
    if ((Get-Content $cfg -Raw) -match '<UseUDPServer>False</UseUDPServer>') {
        $running = Get-Process DS4Windows -ErrorAction SilentlyContinue
        Stop-App DS4Windows, viiper
        (Get-Content $cfg -Raw) -replace '<UseUDPServer>False</UseUDPServer>', '<UseUDPServer>True</UseUDPServer>' -replace '<UDPServerListenAddress>[^<]*<', '<UDPServerListenAddress>127.0.0.1<' |
            Set-Content $cfg -NoNewline
        if ($running) { Start-ScheduledTask 'DS4Windows' -ErrorAction SilentlyContinue }
        Changed
    }
    # VIIPER's USB/IP server listens on 127.0.0.1 but attaches each virtual pad through "localhost", which Windows tries as
    # ::1 first and gives up on after 2 s, twice per reconnect (pad, then its audio). Listening on ::1 saves those 4 s.
    $vc = "$Roaming\VIIPER\server.json"
    if ((Test-Path "$ds4Dir\VIIPER\viiper.exe") -and -not (Test-Path $vc)) {
        $running = Get-Process DS4Windows -ErrorAction SilentlyContinue
        New-Item -ItemType Directory (Split-Path $vc) -Force | Out-Null
        [IO.File]::WriteAllText($vc, '{"usb":{"addr":"[::1]:3241"}}')
        & icacls (Split-Path $vc) /setowner $User.Account /T /C /Q | Out-Null
        if ($running) { Stop-App DS4Windows, viiper; Start-ScheduledTask 'DS4Windows' -ErrorAction SilentlyContinue }
        Changed
    }
}

# Our DS4Windows build (files\ds4windows\quick-detect.patch) looks for a pad 150 ms after Windows reports it, not 2 s.
# quick-detect.sha256 lists each file as: pinned release's sha256, our build's sha256, name. Swapped in only over that
# exact release; the release's own files are kept in $Data\ds4windows-backup, and undo puts them back.
Step 'DS4Windows patch (finds a controller sooner)' {
    if ($xinput -or ($M -and $M.ds4)) { Skip 'not needed'; return }
    if (-not $Cfg.ds4windows_patch) { Skip 'off'; return }
    $src = "$Root\files\ds4windows\quick-detect"; $backup = "$Data\ds4windows-backup"
    $files = @(Get-Content "$src.sha256" | ForEach-Object { $stock, $ours, $name = -split $_; [pscustomobject]@{ Stock = $stock; Ours = $ours; Name = $name } })
    foreach ($f in $files) { if ((Get-Sha256 "$src\$($f.Name)") -ne $f.Ours) { throw "files\ds4windows\quick-detect\$($f.Name) doesn't match quick-detect.sha256" } }
    $todo = @($files | Where-Object { (Get-Sha256 "$ds4Dir\$($_.Name)") -ne $_.Ours })
    if (-not $todo) { return }
    if ($todo | Where-Object { (Get-Sha256 "$ds4Dir\$($_.Name)") -ne $_.Stock }) { Skip 'DS4Windows is not the release the patch was built for'; return }
    $running = Get-Process DS4Windows -ErrorAction SilentlyContinue
    Stop-App DS4Windows, viiper
    try {
        foreach ($f in $todo) {
            $dest = "$ds4Dir\$($f.Name)"
            New-Item -ItemType Directory $backup -Force | Out-Null
            Copy-Item $dest "$backup\$($f.Name)" -Force; Add-Undo @{ file = $dest; backup = "$backup\$($f.Name)" }
            Copy-Item "$src\$($f.Name)" $dest -Force
            if ((Get-Sha256 $dest) -ne $f.Ours) { Copy-Item "$backup\$($f.Name)" $dest -Force; throw "$($f.Name) didn't copy cleanly; put the release's back" }
        }
    } finally { if ($running) { Start-ScheduledTask 'DS4Windows' -ErrorAction SilentlyContinue } }
    Changed
}

Step 'DS4Windows recovers after sleep' {
    if ($xinput -or -not (Test-Path $ds4Exe)) { Skip 'not needed'; return }
    $d = 'C:\ProgramData\DS4Heal'
    Protect-Dir $d
    Copy-Changed "$Root\files\apps\ds4-heal.ps1" "$d\ds4-heal.ps1"
    $resume = New-CimInstance -CimClass (Get-CimClass -Namespace Root/Microsoft/Windows/TaskScheduler -ClassName MSFT_TaskEventTrigger) -ClientOnly
    $resume.Enabled = $true
    $resume.Subscription = '<QueryList><Query Id="0" Path="System"><Select Path="System">*[System[Provider[@Name=''Microsoft-Windows-Power-Troubleshooter''] and EventID=1]]</Select></Query></QueryList>'
    $every = New-ScheduledTaskTrigger -Once -At '2000-01-01' -RepetitionInterval (New-TimeSpan -Minutes 2)
    Set-SystemTask 'DS4Windows heal' "$d\ds4-heal.ps1" @($resume, $every) 2
}

Step 'HidHide: allow DS4Windows, hide the controllers' {
    if ($xinput) { Skip 'Xbox controller: not needed'; return }
    if (-not (Test-Path $hidhideCli)) { Skip 'HidHide needs a restart first'; return }
    $apps = @($ds4Exe)
    if ($M -and $M.hidhide) { $apps += @($M.hidhide.apps | ForEach-Object { From-Snapshot $_ } | Where-Object { $_ -notlike '*DS4Windows.exe' }) }
    $have = (& $hidhideCli --app-list) -join "`n"
    foreach ($a in $apps | Select-Object -Unique) {
        if ((Test-Path $a) -and $have -notmatch [regex]::Escape($a)) {
            $j = Start-Job { & $using:hidhideCli --app-reg $using:a }; if (-not (Wait-Job $j -Timeout 20)) { Stop-Job $j }
            if ((& $hidhideCli --app-list) -join "`n" -notmatch [regex]::Escape($a)) { throw "HidHide did not take $a" }
            Changed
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

Step 'JoyXoff (controller to mouse and keyboard)' {
    if (-not $Cfg.joyxoff) { Skip 'off'; return }
    if (-not (Test-Installed $jxExe $Cfg.joyxoff_sha256)) {
        $msi = Get-Download "https://joyxoff.com/download.php?culture=en&version=$($Cfg.joyxoff_version)" "Joyxoff-$($Cfg.joyxoff_version).msi" $Cfg.joyxoff_sha256
        Install-Exe 'msiexec.exe' "/i `"$msi`" /qn /norestart"
        Set-Installed $jxExe $Cfg.joyxoff_sha256
    }
    if ($Restore -and $M.joyxoff) {   # per-app rules and anything else from the snapshot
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

# The official GameCube controller adapter (USB 057E:0337) needs Windows' WinUSB driver instead of the HID one, which
# fails to start it. Games and emulators that support the adapter directly (Dolphin, SDL-based games) then see its four
# ports. Only once an adapter has been plugged in; from then on a task re-checks when Windows adds a device.
Step 'GameCube controller adapter (WinUSB)' {
    if (-not $Cfg.gamecube_adapter) { Skip 'off'; return }
    if (-not (Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object InstanceId -like 'USB\VID_057E&PID_0337\*') -and -not (Get-ScheduledTask 'GameCube Adapter Driver' -ErrorAction SilentlyContinue)) {
        Skip 'no adapter plugged in'; return   # nothing is set up on PCs without one
    }
    $d = 'C:\ProgramData\GCAdapterDriver'
    Protect-Dir $d
    Copy-Changed "$Root\files\apps\gcadapter-driver.ps1" "$d\gcadapter-driver.ps1"
    $added = New-CimInstance -CimClass (Get-CimClass -Namespace Root/Microsoft/Windows/TaskScheduler -ClassName MSFT_TaskEventTrigger) -ClientOnly
    $added.Enabled = $true
    $added.Subscription = '<QueryList><Query Id="0" Path="Microsoft-Windows-Kernel-PnP/Configuration"><Select Path="Microsoft-Windows-Kernel-PnP/Configuration">*[System[EventID=400]]</Select></Query></QueryList>'
    Set-SystemTask 'GameCube Adapter Driver' "$d\gcadapter-driver.ps1" @((New-ScheduledTaskTrigger -AtStartup), $added) 2
    $r = & powershell -NoProfile -ExecutionPolicy Bypass -File "$d\gcadapter-driver.ps1"
    if ($r -match '^installed') { Changed }
    $r
}

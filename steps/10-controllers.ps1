# Controllers. PlayStation / Switch pads: ViGEmBus + HidHide (latest), DS4Windows (snapshot copy or latest release)
# turning them into an Xbox pad, HidHide hiding the real one from games. Xbox (XInput) pads need none of that.
# JoyXoff (free) maps the pad to mouse and keyboard in apps; its profiles are in files\joyxoff.
$hidhideCli = 'C:\Program Files\Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe'
$ds4Dir = 'C:\Program Files\DS4Windows'
$ds4Exe = "$ds4Dir\DS4Windows.exe"
$xinput = $Cfg.controller -eq 'xbox'
$jxExe = "${env:ProgramFiles(x86)}\Joyxoff\Joyxoff.exe"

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

Step 'JoyXoff (controller to mouse and keyboard)' {
    if (-not $Cfg.joyxoff) { Skip 'off'; return }
    if (-not (Test-Path $jxExe)) {
        $msi = Get-Download "https://joyxoff.com/download.php?culture=en&version=$($Cfg.joyxoff_version)" "Joyxoff-$($Cfg.joyxoff_version).msi" $Cfg.joyxoff_sha256
        Install-Exe 'msiexec.exe' "/i `"$msi`" /qn /norestart"
    }
    if ($Restore -and $M.joyxoff) {   # per-app rules and anything else from the snapshot
        Stop-Service JoyXoffSvc -Force -ErrorAction SilentlyContinue; Stop-App Joyxoff
        $dst = "$env:ProgramData\Joyxoff"
        if (Test-Path $dst) { $bak = "$dst\backup-$(Get-Date -Format yyyyMMdd-HHmmss)"; New-Item -ItemType Directory $bak | Out-Null; Get-ChildItem $dst -File | Copy-Item -Destination $bak }
        Copy-Changed "$Snap\Joyxoff\data" $dst
    }
    Set-Service JoyXoffSvc -StartupType Automatic; Start-Service JoyXoffSvc
}

# Profiles live as text in files\joyxoff (and private\joyxoff, which wins on the same name); JoyXoff's own command line
# exports what it has and imports the ones that differ.
Step 'JoyXoff profiles' {
    if (-not ($Cfg.joyxoff -and (Test-Path $jxExe))) { Skip 'JoyXoff is off or not installed'; return }
    . "$Root\lib\joyxoff.ps1"
    $files = @{}; foreach ($d in "$Root\files\joyxoff", "$Data\joyxoff") { Get-ChildItem "$d\*.txt" -ErrorAction SilentlyContinue | ForEach-Object { $files[$_.Name] = $_.FullName } }
    $tmp = "$env:TEMP\my-console-joyx"; New-Item -ItemType Directory $tmp -Force | Out-Null
    $jx = { param([string[]]$a) Start-Process $jxExe -ArgumentList $a -Wait -WindowStyle Hidden }
    foreach ($f in $files.Values | Sort-Object) {
        $lines = Get-Content $f
        $field = { param($n) foreach ($l in $lines) { if ($l -match "^$n (.+)") { return $Matches[1] } }; '' }
        $path = (& $field path).Replace('%APPDATA%', $Roaming).Replace('%LOCALAPPDATA%', $Local)
        $sel = switch (& $field target) { 'desktop' { '-desktop' } 'keyboard' { '-vk' } default { "-procpath `"$path`"" } }
        if ($path -and -not (Test-Path $path)) { continue }   # the app isn't installed
        $want = ConvertTo-Joyx $lines; $have = "$tmp\have.joyx"; Remove-Item $have -ErrorAction SilentlyContinue
        & $jx "-export -destpath `"$have`" $sel"
        if (-not (Test-Path $have)) { & $jx "-add $sel -procname `"$(& $field name)`"" }
        elseif ([Convert]::ToBase64String([IO.File]::ReadAllBytes($have)[10..3209]) -eq [Convert]::ToBase64String($want[10..3209])) { continue }
        [IO.File]::WriteAllBytes("$tmp\want.joyx", $want)
        & $jx "-import -srcpath `"$tmp\want.joyx`" $sel"
        "$(Split-Path $f -Leaf)"; Changed
    }
    Remove-Item $tmp -Recurse -ErrorAction SilentlyContinue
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

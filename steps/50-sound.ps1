# Surround to a soundbar / AVR behind the TV, no virtual cables and no re-encoding:
#   apps -> Equalizer APO (upmixes stereo-only streams) -> Windows mixer -> "Dolby Atmos for Home Theater"
#        -> Dolby MAT (lossless) over HDMI -> TV (eARC) -> soundbar.
# Without an output that takes Dolby MAT, the TV still becomes the default output and the Atmos parts are skipped.
# Films go through the PC too (5.1 / 7.1, so Audio Lab can lift the dialogue). With "passthrough": true, Kodi and NuvioDeck
# send the film's own Dolby / DTS track to the soundbar instead (exclusive, skipping the upmix and the mixer).
$surround = 'C:\ProgramData\SurroundKeeper\Surround.exe'
$tv = $null

Step 'Sound tools' {
    if (-not $Cfg.sound) { Skip 'off'; return }
    Protect-Dir (Split-Path $surround)
    Build-CSharp "$Root\files\apps\Surround.cs" $surround -Target exe -Extra '/platform:x64'
    Copy-Changed "$Root\files\apps\synctest.mp4" 'C:\ProgramData\AudioLab\synctest.mp4'
    Copy-Changed "$Root\files\apps\spatial-sound.ps1" 'C:\ProgramData\AudioLab\spatial-sound.ps1'   # Audio Lab: Dolby Atmos back on a re-created TV output
}

Step 'TV / soundbar output' {
    if (-not $Cfg.sound) { Skip 'off'; return }
    $rows = @((& $surround probe 2>&1 | Out-String) -split "`r?`n" | Where-Object { $_ -match '\|' } | ForEach-Object {
        [pscustomobject]@{ Name = ($_ -split '\|')[0].Trim(); Mat = $_ -match 'TrueHD/Atmos\(MAT\)=yes'; Dd = $_ -match 'DolbyDigital=yes' }
    } | Where-Object { $_.Name -notmatch 'CABLE|Steam Streaming|Virtual' })
    if ($Cfg.audio_output_match) { $rows = @($rows | Where-Object { $_.Name -like "*$($Cfg.audio_output_match)*" }) }
    $script:tv = @($rows | Where-Object Mat) + @($rows | Where-Object Dd) + $rows | Select-Object -First 1
    if (-not $tv) { Skip 'no output found (is the TV on?)'; return }
    $match = ($tv.Name -replace '^\d+ - ', '' -split ' \(')[0]
    if ((Get-Content 'C:\ProgramData\AudioLab\output.txt' -ErrorAction SilentlyContinue) -ne $match) { Set-Content 'C:\ProgramData\AudioLab\output.txt' $match; Changed }
    & $surround default $match | Out-Null
    Set-LogonTask 'Sound Output' 'C:\ProgramData\AudioLab\AudioLab.exe' '--watch' 15   # TV as output, upmix for stereo only
    foreach ($old in 'Surround Encoder', 'Surround Guard') { if (Get-ScheduledTask $old -ErrorAction SilentlyContinue) { Unregister-ScheduledTask $old -Confirm:$false; Changed } }
    "$($tv.Name)$(if ($tv.Mat) { ', takes Dolby Atmos' } else { ', no Dolby Atmos (MAT): plain PCM' })"
}

Step 'Soundbar stays on while nothing plays, PC still sleeps' {
    $keep = $Cfg.sound -and $Cfg.keep_soundbar_awake
    if (-not ($keep -or $Cfg.sleep)) { Skip 'off'; return }
    $d = 'C:\ProgramData\SoundKeepAlive'
    Protect-Dir $d 'idle.txt'   # SoundKeepAlive tells Idle Sleep how long nobody has touched the PC
    Build-CSharp "$Root\files\apps\SoundKeepAlive.cs" "$d\SoundKeepAlive.exe"
    Set-LogonTask 'Soundbar Keep-Alive' "$d\SoundKeepAlive.exe" $(if ($keep) { '' } else { '--no-sound' }) 20
    if ($Cfg.sleep) { Copy-Changed "$Root\files\apps\idle-sleep.ps1" "$d\idle-sleep.ps1"; Set-SystemTask 'Idle Sleep' "$d\idle-sleep.ps1" -Minutes 2 }
}

Step 'Dolby Access (Dolby Atmos for Home Theater)' {
    if (-not ($Cfg.sound -and $tv -and $tv.Mat)) { Skip 'no Atmos output'; return }
    # the watcher picks Atmos in Settings by itself after Windows re-creates the TV's output (Settings shows for a few seconds)
    $auto = 'C:\ProgramData\AudioLab\spatial-auto.txt'
    if ($Cfg.spatial_auto -and -not (Test-Path $auto)) { New-Item $auto -ItemType File | Out-Null; Changed }
    elseif (-not $Cfg.spatial_auto -and (Test-Path $auto)) { Remove-Item $auto; Changed }
    if (Get-AppxPackage -AllUsers DolbyLaboratories.DolbyAccess) { return }
    $winget = "$Local\Microsoft\WindowsApps\winget.exe"
    $log = "$Data\logs\dolby-install.log"
    Invoke-AsUser "$env:WINDIR\System32\conhost.exe" "--headless cmd /c `"`"$winget`" install --id 9N0866FS04W8 -s msstore --accept-package-agreements --accept-source-agreements --disable-interactivity > `"$log`" 2>&1`"" 300 | Out-Null
    if (-not (Get-AppxPackage -AllUsers DolbyLaboratories.DolbyAccess)) { throw "Dolby Access did not install: $(Get-Content $log -Raw -ErrorAction SilentlyContinue)" }
    Changed
}

Step 'Equalizer APO stereo upmix' {
    if (-not ($Cfg.sound -and $Cfg.stereo_upmix -and $tv)) { Skip 'off or no output'; return }
    $eapo = 'C:\Program Files\EqualizerAPO'
    if (-not (Test-Path "$eapo\EqualizerAPO.dll")) {
        $setup = Get-Download $Cfg.equalizerapo_url 'EqualizerAPO-x64.exe' $Cfg.equalizerapo_sha256
        $p = Start-Process $setup -ArgumentList '/S' -PassThru
        for ($i = 0; $i -lt 90 -and -not $p.HasExited; $i++) { Start-Sleep 2; Stop-App DeviceSelector }
        if (-not (Test-Path "$eapo\EqualizerAPO.dll")) { throw 'Equalizer APO did not install' }
        Changed
    }
    if (-not (Test-Path "$eapo\qt.conf")) { Set-Content "$eapo\qt.conf" "[Paths]`r`nPlugins = qt"; Changed }   # DeviceSelector finds its Qt plugins
    $conf = "$eapo\config\config.txt"   # ours unless someone else wrote it; the old one only touched 2-channel streams, which never come through
    if (-not (Test-Path $conf) -or -not (Select-String $conf -Pattern 'Audio Lab|controller-pc|my-console' -Quiet) -or (Select-String $conf -Pattern 'inputChannelCount == 2' -Quiet)) {
        Copy-Item "$Root\files\apps\eqapo-upmix.txt" $conf -Force; Changed      # Audio Lab rewrites it from here on
        if (Test-Path 'C:\ProgramData\AudioLab\upmix.ini') { Start-Process 'C:\ProgramData\AudioLab\AudioLab.exe' '--write-config' -Wait }   # keep the saved levels
    }
    & icacls $conf /grant '*S-1-5-32-545:M' /C /Q | Out-Null
    if ($Restore -and $M.audio -and $M.audio.upmixIni) { Copy-Changed "$Snap\upmix.ini" 'C:\ProgramData\AudioLab\upmix.ini' }
    # your own tuning from the private folder (assets\audiolab: upmix.ini levels, custom.txt extra filters, room.txt),
    # on a new install only: what you change in Audio Lab afterwards stays
    $mine = @('upmix.ini', 'custom.txt', 'room.txt' | Where-Object { (Test-Path "$Data\assets\audiolab\$_") -and -not (Get-Content "C:\ProgramData\AudioLab\$_" -ErrorAction SilentlyContinue) })
    foreach ($f in $mine) { Copy-Item "$Data\assets\audiolab\$f" "C:\ProgramData\AudioLab\$f" -Force; Changed }
    if ($mine) { Start-Process 'C:\ProgramData\AudioLab\AudioLab.exe' '--write-config' -Wait; "your Audio Lab tuning: $($mine -join ', ')" }
    # Windows re-creates the TV output under a new ID after some driver updates: attach to it again, now and at startup
    $r = & "$Root\files\apps\eapo-attach.ps1"; if ($r) { Changed; $r }
}

# Windows re-creates the TV output under a new ID after some reboots and driver updates; this task puts Equalizer APO back
# on it (at startup, and when Audio Lab asks). Registered even when the TV is off during setup.
Step 'Equalizer APO follows the TV output' {
    if (-not ($Cfg.sound -and $Cfg.stereo_upmix)) { Skip 'off'; return }
    Set-SystemTask 'Equalizer APO attach' "$Root\files\apps\eapo-attach.ps1" @(New-ScheduledTaskTrigger -AtStartup) 5
}

Step 'Spatial sound' {
    if (-not ($Cfg.sound -and $tv -and $tv.Mat)) { Skip 'no Atmos output'; return }
    $on = @(Get-Process audiodg -ErrorAction SilentlyContinue | ForEach-Object { $_.Modules } | Where-Object ModuleName -match 'DolbyMat').Count -gt 0
    if (-not $on) { Note "Turn on Dolby Atmos once: Settings > System > Sound > $($tv.Name) > Spatial sound = Dolby Atmos for Home Theater. Then try Audio Lab (Playnite > Media)." }
}

Step 'Kodi sound (7.1, passthrough when set)' {
    $gui = "$Roaming\Kodi\userdata\guisettings.xml"
    if (-not ($Cfg.sound -and (Test-Path $gui))) { Skip 'no Kodi settings yet'; return }
    if (Get-Process kodi -ErrorAction SilentlyContinue) { Skip 'Kodi is open: updated on the next run'; return }
    # Normal sound stays on DirectSound (shared, so it goes through Dolby Atmos for Home Theater and the upmix);
    # Kodi's WASAPI output is exclusive, which is what passthrough needs.
    $want = [ordered]@{ 'audiooutput.channels' = '10' }   # 7.1, the output's own layout
    if ($Cfg.passthrough -and $tv -and $tv.Dd) {
        $want['audiooutput.passthrough'] = 'true'; $want['audiooutput.passthroughdevice'] = 'WASAPI:default'
        foreach ($c in 'ac3', 'eac3', 'truehd', 'dts', 'dtshd') { $want["audiooutput.$($c)passthrough"] = 'true' }
    }
    [xml]$x = Get-Content $gui -Raw; $dirty = $false
    foreach ($id in $want.Keys) {
        $n = $x.settings.SelectSingleNode("setting[@id='$id']")
        if (-not $n) { $n = $x.settings.AppendChild($x.CreateElement('setting')); $n.SetAttribute('id', $id) }
        if ($n.InnerText -ne $want[$id] -or $n.HasAttribute('default')) { $n.InnerText = $want[$id]; $n.RemoveAttribute('default'); $dirty = $true }
    }
    if ($dirty) { $x.Save($gui); Changed }
}

Step 'MPC-HC outputs all channels' {
    Use-UserHive { param($U)
        $k = "$U\Software\MPC-HC\MPC-HC\Settings"
        if (Test-Path $k) { Set-Reg $k SpeakerChannels 6 } else { Skip 'MPC-HC not used' }
    }
}

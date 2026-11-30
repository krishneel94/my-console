# Surround to a soundbar / AVR behind the TV, no virtual cables and no re-encoding:
#   apps -> Equalizer APO (upmixes stereo-only streams) -> Windows mixer -> "Dolby Atmos for Home Theater"
#        -> Dolby MAT (lossless) over HDMI -> TV (eARC) -> soundbar.
# Without an output that takes Dolby MAT, the TV still becomes the default output and the Atmos parts are skipped.
$surround = 'C:\ProgramData\SurroundKeeper\Surround.exe'
$tv = $null

Step 'Sound tools' {
    if (-not $Cfg.sound) { Skip 'off'; return }
    Protect-Dir (Split-Path $surround)
    Build-CSharp "$Root\files\apps\Surround.cs" $surround -Target exe -Extra '/platform:x64'
    Copy-Changed "$Root\files\apps\synctest.mp4" 'C:\ProgramData\AudioLab\synctest.mp4'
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
    Set-LogonTask 'Sound Output' 'C:\ProgramData\AudioLab\AudioLab.exe' '--apply' 15
    foreach ($old in 'Surround Encoder', 'Surround Guard') { if (Get-ScheduledTask $old -ErrorAction SilentlyContinue) { Unregister-ScheduledTask $old -Confirm:$false; Changed } }
    "$($tv.Name)$(if ($tv.Mat) { ', takes Dolby Atmos' } else { ', no Dolby Atmos (MAT): plain PCM' })"
}

Step 'Dolby Access (Dolby Atmos for Home Theater)' {
    if (-not ($Cfg.sound -and $tv -and $tv.Mat)) { Skip 'no Atmos output'; return }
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
    if (-not (Test-Path "$eapo\config\config.txt") -or -not (Select-String "$eapo\config\config.txt" -Pattern 'Audio Lab|controller-pc' -Quiet)) {
        Copy-Item "$Root\files\apps\eqapo-upmix.txt" "$eapo\config\config.txt" -Force; Changed      # Audio Lab rewrites it from here on
    }
    & icacls "$eapo\config\config.txt" /grant '*S-1-5-32-545:M' /C /Q | Out-Null
    if ($Restore -and $M.audio -and $M.audio.upmixIni) { Copy-Changed "$Snap\upmix.ini" 'C:\ProgramData\AudioLab\upmix.ini' }
    if (-not (Get-ChildItem 'HKLM:\SOFTWARE\EqualizerAPO\Child APOs' -ErrorAction SilentlyContinue)) {
        Note "Attach Equalizer APO once: run $eapo\DeviceSelector.exe, tick $($tv.Name), OK, restart."
    }
}

Step 'Spatial sound' {
    if (-not ($Cfg.sound -and $tv -and $tv.Mat)) { Skip 'no Atmos output'; return }
    $on = @(Get-Process audiodg -ErrorAction SilentlyContinue | ForEach-Object { $_.Modules } | Where-Object ModuleName -match 'DolbyMat').Count -gt 0
    if (-not $on) { Note "Turn on Dolby Atmos once: Settings > System > Sound > $($tv.Name) > Spatial sound = Dolby Atmos for Home Theater. Then try Audio Lab (Playnite > Media)." }
}

Step 'MPC-HC outputs all channels' {
    Use-UserHive { param($U)
        $k = "$U\Software\MPC-HC\MPC-HC\Settings"
        if (Test-Path $k) { Set-Reg $k SpeakerChannels 6 } else { Skip 'MPC-HC not used' }
    }
}

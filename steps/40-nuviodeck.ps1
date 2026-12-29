# NuvioDeck (latest release), the JoyXoff keyboard fix (stand-in xinput1_4.dll / winmm.dll that hide the controller
# from NuvioDeck while the on-screen keyboard is open), and our patch (files\nuviodeck), which a SYSTEM task
# re-applies at startup and daily so NuvioDeck updates get re-patched. Also a stand-in libmpv
# (files\apps\nuviodeck-passthrough) that turns on Dolby / DTS passthrough, which NuvioDeck has no setting for (only with
# "passthrough": true).
$ndDir = 'C:\Program Files\NuvioDeck'
$patchDir = 'C:\ProgramData\NuvioDeckPatch'

Step 'NuvioDeck' {
    if (-not $Cfg.nuviodeck) { Skip 'off'; return }
    if (-not (Test-Installed "$ndDir\NuvioDeck.exe" (Get-PinSha $Cfg.nuviodeck_repo))) {
        $a = Get-GitHubAsset $Cfg.nuviodeck_repo '(?i)windows.*\.msi$'
        Stop-App NuvioDeck
        Install-Exe 'msiexec.exe' "/i `"$(Get-Download $a.Url $a.Name $a.Sha256)`" /qn /norestart"
        Set-Installed "$ndDir\NuvioDeck.exe" $a.Sha256
        "installed $($a.Version)"
    }
    if ($Restore -and $M.nuviodeck -and $M.nuviodeck.hasAppData) { Copy-Changed "$Snap\NuvioDeck\appdata" "$Roaming\NuvioDeck" }
}

Step 'NuvioDeck keyboard fix' {
    if (-not $Cfg.nuviodeck) { Skip 'off'; return }
    if (-not (Test-Path "$Root\files\build\xinput1_4.dll")) { Skip 'not in this copy (release zips include it)'; return }
    $same = @('xinput1_4.dll', 'winmm.dll' | Where-Object { (Test-Path "$ndDir\$_") -and (Get-Sha256 "$Root\files\build\$_") -eq (Get-Sha256 "$ndDir\$_") }).Count -eq 2
    if ($same -and (Test-Path "$ndDir\winmm_sys.dll")) { return }
    if (Get-Process NuvioDeck -ErrorAction SilentlyContinue) { Skip 'NuvioDeck is open: updated on the next run'; return }
    foreach ($f in 'xinput1_4.dll', 'winmm.dll') { Copy-Changed "$Root\files\build\$f" "$ndDir\$f" }
    Copy-Changed "$env:WINDIR\System32\winmm.dll" "$ndDir\winmm_sys.dll"    # the real one the stand-in forwards to
}

Step 'NuvioDeck audio passthrough' {
    if (-not ($Cfg.nuviodeck -and $Cfg.sound -and $Cfg.passthrough)) {   # films go through the PC: NuvioDeck uses its own player
        Use-UserHive { param($U) if (Get-ItemProperty "$U\Environment" -Name NUVIO_LIBMPV_PATH -ErrorAction SilentlyContinue) { Remove-ItemProperty "$U\Environment" NUVIO_LIBMPV_PATH; Changed } }
        Skip 'off'; return
    }
    if (-not (Test-Path "$Root\files\build\mpv-passthrough.dll")) { Skip 'not in this copy (release zips include it)'; return }
    New-Item -ItemType Directory $patchDir -Force | Out-Null; Protect-Dir $patchDir
    Copy-Changed "$Root\files\build\mpv-passthrough.dll" "$patchDir\mpv-passthrough.dll"
    Use-UserHive { param($U) Set-Reg "$U\Environment" NUVIO_LIBMPV_PATH "$patchDir\mpv-passthrough.dll" String }   # NuvioDeck loads its player library from here
}

Step 'NuvioDeck patch (controller menus, PlayStation icons)' {
    if (-not ($Cfg.nuviodeck -and $Cfg.nuviodeck_patch)) { Skip 'off'; return }
    Copy-Changed "$Root\files\nuviodeck" $patchDir
    Remove-Item "$patchDir\keyboard*" -Recurse -Force -ErrorAction SilentlyContinue   # no longer used
    Protect-Dir $patchDir
    New-Item -ItemType Directory "$patchDir\requests" -Force | Out-Null
    if ($Cfg.controller -eq 'xbox') { if (-not (Test-Path "$patchDir\xbox")) { Set-Content "$patchDir\xbox" '' } } else { Remove-Item "$patchDir\xbox" -ErrorAction SilentlyContinue }
    & icacls "$patchDir\requests" /grant '*S-1-5-32-545:(OI)(CI)M' /C /Q | Out-Null
    Set-SystemTask 'NuvioDeck Patch' "$patchDir\patch.ps1" @((New-ScheduledTaskTrigger -AtStartup), (New-ScheduledTaskTrigger -Daily -At 4am))
    $o = (& powershell -NoProfile -ExecutionPolicy Bypass -File "$patchDir\patch.ps1") -join ' '
    if ($o -notmatch 'already patched') { Changed }
    $o
}

# NuvioCodeineXO isn't installed by setup (a Nuvio Desktop fork some prefer); when it's there, the same kind of patch
Step 'NuvioCodeineXO patch (player buttons, PlayStation icons)' {
    $dir = 'C:\ProgramData\CodeinePatch'
    if (-not ($Cfg.codeine_patch -and (Test-Path "$Local\Programs\NuvioCodeineXO\app"))) { Skip 'off or not installed'; return }
    Copy-Changed "$Root\files\codeine" $dir
    Protect-Dir $dir
    New-Item -ItemType Directory "$dir\requests" -Force | Out-Null
    if ($Cfg.controller -eq 'xbox') { if (-not (Test-Path "$dir\xbox")) { Set-Content "$dir\xbox" '' } } else { Remove-Item "$dir\xbox" -ErrorAction SilentlyContinue }
    Set-SystemTask 'Nuvio Patch' "$dir\patch.ps1" @((New-ScheduledTaskTrigger -AtStartup), (New-ScheduledTaskTrigger -Daily -At 4am))
    $o = (& powershell -NoProfile -ExecutionPolicy Bypass -File "$dir\patch.ps1") -join ' '
    if ($o -notmatch 'already patched') { Changed }
    $o
}

# Live sports in Nuvio (or Stremio): the Nuvio Live Sports addon (rajhodedara/live-sport-plugin) hosted on this PC,
# with its own Node, started hidden at boot as LOCAL SERVICE. It listens on the PC's Tailscale address when there is
# one, so phones and TVs signed in to your tailnet can use it too, else only on this PC.
$lsDir = 'C:\ProgramData\LiveSports'

function Stop-LiveSports {
    if (Get-ScheduledTask 'Live Sports' -ErrorAction SilentlyContinue) { Stop-ScheduledTask 'Live Sports' }
    Get-CimInstance Win32_Process -Filter "Name='cmd.exe' or Name='node.exe'" | Where-Object { "$($_.ExecutablePath) $($_.CommandLine)" -like "*$lsDir\*" } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
}

Step 'Live sports (Nuvio addon)' {
    if (-not $Cfg.live_sports) { Skip 'off'; return }
    $node = "$lsDir\node\node.exe"; $app = "$lsDir\app"; $fresh = $false
    New-Item -ItemType Directory $lsDir -Force | Out-Null
    if (-not (Test-Installed $node $Cfg.node_sha256)) {
        $zip = Get-Download $Cfg.node_url (Split-Path $Cfg.node_url -Leaf) $Cfg.node_sha256
        Stop-LiveSports; Remove-Item "$lsDir\node", "$lsDir\node-*" -Recurse -Force -ErrorAction SilentlyContinue
        Exec tar.exe -xf $zip -C $lsDir
        Move-Item "$lsDir\$((Split-Path $zip -Leaf) -replace '\.zip$')" "$lsDir\node"
        Set-Installed $node $Cfg.node_sha256; $fresh = $true
    }
    if (-not (Test-Installed "$app\src\index.js" $Cfg.live_sports_sha256)) {
        $tgz = Get-Download $Cfg.live_sports_url 'live-sport-plugin.tar.gz' $Cfg.live_sports_sha256
        Stop-LiveSports; Remove-Item $app, "$lsDir\live-sport-plugin-*" -Recurse -Force -ErrorAction SilentlyContinue
        Exec tar.exe -xzf $tgz -C $lsDir
        Move-Item (Get-ChildItem "$lsDir\live-sport-plugin-*" -Directory)[0].FullName $app
        $npm = "$lsDir\node\node_modules\npm\bin\npm-cli.js"
        foreach ($d in $app, "$app\resolver") { Push-Location $d; try { Exec $node $npm ci --omit=dev --ignore-scripts --no-audit --no-fund --loglevel=error --update-notifier=false } finally { Pop-Location } }
        Push-Location $app; try { Exec $node scripts\prepare-timezone-data.cjs | Out-Null } finally { Pop-Location }
        New-Item -ItemType Directory "$app\data", "$app\src\providers\yaml" -Force | Out-Null
        Set-Installed "$app\src\index.js" $Cfg.live_sports_sha256; $fresh = $true
    }
    $ip = (Get-NetIPAddress -InterfaceAlias Tailscale -AddressFamily IPv4 -ErrorAction SilentlyContinue | Select-Object -First 1).IPAddress
    $bind = if ($ip) { $ip } else { '127.0.0.1' }
    if (-not (Test-Path "$lsDir\secret")) { $b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); Set-Content "$lsDir\secret" (-join ($b | ForEach-Object { $_.ToString('x2') })) }
    $tz = (Get-ChildItem "$app\.timezone-data" -Directory | Select-Object -First 1).FullName
    $envText = "NODE_ENV=production`nPORT=7000`nHOST=$bind`nADDON_URL=http://$($bind):7000`nDONATION_URL=disabled`nICU_TIMEZONE_FILES_DIR=$tz`nAPP_SECRET=$((Get-Content "$lsDir\secret").Trim())`n"
    if ((Get-Content "$app\.env" -Raw -ErrorAction SilentlyContinue) -ne $envText) { Set-Content "$app\.env" $envText -NoNewline; $fresh = $true }
    $loop = "@echo off`r`ncd /d `"$app`"`r`n:loop`r`nif exist ..\logs\live-sports.log for %%F in (..\logs\live-sports.log) do if %%~zF GTR 10000000 move /y %%F ..\logs\live-sports.old.log >nul`r`n`"$node`" src\index.js >nul 2>> ..\logs\live-sports.log`r`nping -n 31 127.0.0.1 >nul`r`ngoto loop`r`n"
    if ((Get-Content "$lsDir\run.cmd" -Raw -ErrorAction SilentlyContinue) -ne $loop) { Set-Content "$lsDir\run.cmd" $loop -NoNewline -Encoding ASCII; $fresh = $true }
    if ($fresh) {
        Protect-Dir $lsDir
        New-Item -ItemType Directory "$lsDir\logs" -Force | Out-Null
        & icacls $lsDir /grant '*S-1-5-19:(OI)(CI)RX' /C /Q | Out-Null
        foreach ($d in "$lsDir\logs", "$app\data", "$app\src\providers\yaml") { & icacls $d /grant '*S-1-5-19:(OI)(CI)M' /C /Q | Out-Null }
        foreach ($f in "$lsDir\secret", "$app\.env") { & icacls $f /inheritance:r /grant:r '*S-1-5-18:F' '*S-1-5-32-544:F' '*S-1-5-19:R' /C /Q | Out-Null }
        Stop-LiveSports; Changed
    }
    $a = New-ScheduledTaskAction -Execute "$env:WINDIR\System32\cmd.exe" -Argument "/c `"$lsDir\run.cmd`"" -WorkingDirectory $lsDir
    $p = New-ScheduledTaskPrincipal -UserId 'NT AUTHORITY\LOCAL SERVICE' -LogonType ServiceAccount
    $s = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -DontStopOnIdleEnd
    $t = New-ScheduledTaskTrigger -AtStartup; $t.Delay = 'PT30S'
    $task = New-ScheduledTask -Action $a -Trigger $t -Principal $p -Settings $s
    $h = Get-TaskHash $task
    if ((Get-ScheduledTask 'Live Sports' -ErrorAction SilentlyContinue).Description -ne $h) {
        $task.Description = $h; Add-Undo @{ task = 'Live Sports' }
        Stop-LiveSports; Register-ScheduledTask 'Live Sports' -InputObject $task -Force | Out-Null; Changed
    }
    if ($ip -and -not (Get-NetFirewallRule -Name 'my-console-live-sports' -ErrorAction SilentlyContinue)) {   # only devices on the tailnet
        New-NetFirewallRule -Name 'my-console-live-sports' -DisplayName 'Live Sports (Tailscale only)' -Direction Inbound -Action Allow -Protocol TCP `
            -LocalPort 7000 -RemoteAddress 100.64.0.0/10 -Program $node -Profile Any | Out-Null
        Add-Undo @{ fw = 'my-console-live-sports' }; Changed
    }
    if ((Get-ScheduledTask 'Live Sports').State -ne 'Running') { Start-ScheduledTask 'Live Sports' }
    $url = "http://$($bind):7000/manifest.json"
    $ok = $false; for ($i = 0; $i -lt 45 -and -not $ok; $i++) { try { $ok = [bool](Invoke-RestMethod $url -TimeoutSec 5).id } catch { Start-Sleep 2 } }
    if (-not $ok) { throw "no answer from $url (see $lsDir\logs\live-sports.log)" }
    if ($Run.Changed) { Note "Live sports: in Nuvio, Settings > Addons, add $url" }
    $url
}

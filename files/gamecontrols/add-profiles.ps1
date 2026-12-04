# Runs as SYSTEM when GameControls (Playnite) asks: gives each requested game an empty JoyXoff profile, so the sticks
# only drive the game. The touchpad still works as a mouse (DS4Windows), and other apps keep their controls after Alt+Tab.
$here = Split-Path $MyInvocation.MyCommand.Path
. "$here\joyxoff.ps1"
$jxExe = "${env:ProgramFiles(x86)}\Joyxoff\Joyxoff.exe"
$jx = { param([string]$a) Start-Process $jxExe -ArgumentList $a -Wait -WindowStyle Hidden }
$log = { param($m) Add-Content "$here\log.txt" "$(Get-Date -Format s) $m" }
$added = $false
$profile = 'target process', 'Guide = turn off controller',
    'settings 010200000000000000000000000000000900000000000000000000002700000000000000030000000000000000000000000024400000000000004e408151aac9e3ce723fabaaaaaaaaaaca3f437b09ed25b4d73f000000000000e03f000000000000e03f011f0000000000000000000000000000'
foreach ($req in Get-ChildItem "$here\requests\*.txt" -ErrorAction SilentlyContinue) {
    $exe = "$(Get-Content $req.FullName -TotalCount 1)".Trim(); Remove-Item $req.FullName -Force
    # only a program that is running now, by a plain path (it goes on JoyXoff's command line)
    if ($exe -notmatch '^[A-Za-z]:\\[^"]+\.exe$' -or -not (Get-Process | Where-Object Path -eq $exe)) { & $log "skipped $exe"; continue }
    $tmp = "$env:TEMP\game.joyx"; Remove-Item $tmp -ErrorAction SilentlyContinue
    & $jx "-export -destpath `"$tmp`" -procpath `"$exe`""
    if (Test-Path $tmp) { continue }   # it already has a profile, ours or one you made
    & $jx "-add -procpath `"$exe`" -procname `"$([IO.Path]::GetFileNameWithoutExtension($exe))`""
    [IO.File]::WriteAllBytes($tmp, (ConvertTo-Joyx $profile))
    & $jx "-import -srcpath `"$tmp`" -procpath `"$exe`""
    & $log "added $exe"; $added = $true
}
# JoyXoff reads its profiles when it starts: restart its window for whoever was running it
$jxProc = Get-CimInstance Win32_Process -Filter "Name='Joyxoff.exe'" | Select-Object -First 1
if ($added -and $jxProc) {
    $owner = Invoke-CimMethod -InputObject $jxProc -MethodName GetOwner
    Stop-Process -Id $jxProc.ProcessId -Force; Start-Sleep 1
    $p = New-ScheduledTaskPrincipal -UserId "$($owner.Domain)\$($owner.User)" -LogonType Interactive -RunLevel Highest
    $args_ = $jxProc.CommandLine -replace '^\s*("[^"]*"|\S+)\s*'   # start it the way it was started
    $act = if ($args_) { New-ScheduledTaskAction -Execute $jxExe -Argument $args_ } else { New-ScheduledTaskAction -Execute $jxExe }
    Register-ScheduledTask 'JoyXoff restart' -Action $act -Principal $p -Force | Out-Null
    Start-ScheduledTask 'JoyXoff restart'; Start-Sleep 3; Unregister-ScheduledTask 'JoyXoff restart' -Confirm:$false
    & $log "restarted JoyXoff for $($owner.User)"
}

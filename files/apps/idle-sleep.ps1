# Started by SoundKeepAlive once nobody has used the PC for Windows' sleep time. Sleeps unless a program or service
# asks Windows to stay awake (a film, a download); drivers' requests, like the TV's open audio stream, don't count.
$busy = @(powercfg /requests | Select-String '^\[(PROCESS|SERVICE)\]' | ForEach-Object { $_.Line })
Set-Content "$PSScriptRoot\idle-sleep.log" "$(Get-Date -Format s) $(if ($busy) { 'kept awake by ' + ($busy -join ', ') } else { 'sleeping' })"
if ($busy) { return }
Add-Type -AssemblyName System.Windows.Forms
[void][Windows.Forms.Application]::SetSuspendState('Suspend', $false, $false)

# Started by SoundKeepAlive every 5 minutes once nobody has touched the PC for 5 (idle.txt: minutes since the last input).
# Sleeps once both the last input and the last time a program or service asked Windows to stay awake (a film, a
# download) are Windows' sleep time ago, as Windows itself would. Drivers' requests, like the TV's open audio stream,
# don't count.
$busy = @(powercfg /requests | Select-String '^\[(PROCESS|SERVICE)\]' | ForEach-Object { $_.Line })
$last = "$PSScriptRoot\last-busy.txt"
if ($busy) { Set-Content $last (Get-Date -Format o); Set-Content "$PSScriptRoot\idle-sleep.log" "$(Get-Date -Format s) kept awake by $($busy -join ', ')"; return }
$q = powercfg /q SCHEME_CURRENT SUB_SLEEP STANDBYIDLE | Select-String 'Current AC'
$sleep = [Convert]::ToInt32(($q.Line -split ':')[1].Trim(), 16) / 60
if (-not $sleep) { return }
$sinceInput = [double](Get-Content "$PSScriptRoot\idle.txt" -ErrorAction SilentlyContinue)
$playback = if (Test-Path $last) { ((Get-Date) - [datetime](Get-Content $last)).TotalMinutes } else { [double]::MaxValue }
$idle = [Math]::Min($sinceInput, $playback)
Set-Content "$PSScriptRoot\idle-sleep.log" "$(Get-Date -Format s) idle $([int]$idle) of $sleep min ($([int]$sinceInput) since input, $(if ($playback -lt 1e6) { [int]$playback } else { 'no' }) since playback)"
if ($idle -lt $sleep) { return }
Add-Type -AssemblyName System.Windows.Forms
[void][Windows.Forms.Application]::SetSuspendState('Suspend', $false, $false)

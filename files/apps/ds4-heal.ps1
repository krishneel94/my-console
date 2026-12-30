# Restarts DS4Windows (and the VIIPER it starts) when its link to VIIPER has gone stale: after the PC sleeps, the pad
# connects but no virtual Xbox pad appears. Runs on wake and every 2 minutes; at most one restart per 5 minutes.
$stamp = "$PSScriptRoot\last-restart.txt"
$last = try { [datetime](Get-Content $stamp -Raw -ErrorAction Stop) } catch { [datetime]::MinValue }
if ((Get-Date) - $last -lt [TimeSpan]::FromMinutes(5)) { return }
$ds4 = Get-Process DS4Windows -ErrorAction SilentlyContinue | Sort-Object StartTime | Select-Object -First 1
if (-not $ds4) { return }
$woke = (Get-WinEvent -FilterHashtable @{ LogName = 'System'; ProviderName = 'Microsoft-Windows-Power-Troubleshooter'; Id = 1 } -MaxEvents 1 -ErrorAction SilentlyContinue).TimeCreated
$stale = $woke -and $woke -gt $ds4.StartTime
if (-not $stale) {
    $log = Get-ChildItem 'C:\Users\*\AppData\Roaming\DS4Windows\Logs\ds4windows_log.txt' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 1
    $bad = if ($log) { Get-Content $log.FullName -Tail 3000 | Where-Object { $_ -match 'VIIPER is running, but its connection check failed' } | Select-Object -Last 1 }
    $stale = $bad -and [datetime]$bad.Substring(0, 19) -gt $ds4.StartTime
}
if (-not $stale) { return }
if ($woke -and (Get-Date) - $woke -lt [TimeSpan]::FromSeconds(20)) { Start-Sleep 5 }
Set-Content $stamp (Get-Date -Format o)
Get-Process DS4Windows, viiper -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 2
Start-ScheduledTask 'DS4Windows'

# Turns the TV on with Wake-on-LAN when the PC starts or wakes, unless a timer woke the PC (updates at night).
# tv-mac.txt holds the TV's MAC address. The TV must allow it: Samsung "Power On with Mobile", LG "Turn on via Wi-Fi",
# Sony "Remote start".
$ev = Get-WinEvent -FilterHashtable @{ LogName = 'System'; ProviderName = 'Microsoft-Windows-Power-Troubleshooter'; Id = 1; StartTime = (Get-Date).AddMinutes(-2) } -MaxEvents 1 -ErrorAction SilentlyContinue
if ($ev -and $ev.Message -match 'Wake Source:.*Timer') { return }
$mac = [byte[]](((Get-Content "$PSScriptRoot\tv-mac.txt" -Raw) -replace '[^0-9A-Fa-f]', '' -split '(..)' -ne '') | ForEach-Object { [Convert]::ToByte($_, 16) })
if ($mac.Count -ne 6) { return }
$packet = [byte[]](@(0xFF) * 6 + $mac * 16)
$u = New-Object Net.Sockets.UdpClient; $u.EnableBroadcast = $true
# the network can take a while to come back after sleep, so keep sending for a minute
for ($i = 0; $i -lt 12; $i++) {
    $to = @('255.255.255.255')
    foreach ($ip in Get-NetIPAddress -AddressFamily IPv4 -AddressState Preferred -ErrorAction SilentlyContinue | Where-Object { $_.PrefixOrigin -ne 'WellKnown' -and $_.IPAddress -notlike '169.254.*' }) {
        $a = ([Net.IPAddress]::Parse($ip.IPAddress)).GetAddressBytes()   # this network's broadcast address
        for ($k = 0; $k -lt 4; $k++) { $a[$k] = $a[$k] -bor (0xFF -shr [Math]::Min(8, [Math]::Max(0, $ip.PrefixLength - 8 * $k))) }
        $to += ([Net.IPAddress]::new($a)).ToString()
    }
    foreach ($t in $to) { try { [void]$u.Send($packet, $packet.Length, $t, 9) } catch { } }
    Start-Sleep 5
}
$u.Close()

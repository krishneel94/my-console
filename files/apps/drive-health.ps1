# Drive health: runs as SYSTEM at startup and daily ("Drive Health" task). Reads Windows' health status and the drives'
# SMART counters and writes, in C:\ProgramData\Drives:
#   drives.json   the latest reading (the Drives tile shows it)
#   history.csv   one line per drive per run, to see a counter creep up
#   alert.txt     one line when something needs attention, else empty (Console Pad shows it on the TV, in Playnite)
$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot
$last = @{}; if (Test-Path "$dir\drives.json") { foreach ($d in (Get-Content "$dir\drives.json" -Raw | ConvertFrom-Json).drives) { $last[$d.serial] = $d } }

# SMART attributes by drive (MSStorageDriver_FailurePredictData; NVMe drives don't have these, Windows' counters cover them)
$smart = @{}
foreach ($s in Get-CimInstance -Namespace root\wmi MSStorageDriver_FailurePredictData -ErrorAction SilentlyContinue) {
    $a = @{}; $v = $s.VendorSpecific
    for ($i = 2; $i + 11 -lt $v.Count; $i += 12) {
        if ($v[$i] -eq 0) { continue }
        $raw = [uint64]0; for ($k = 5; $k -ge 0; $k--) { $raw = $raw * 256 + $v[$i + 5 + $k] }
        $a[[int]$v[$i]] = @{ cur = [int]$v[$i + 3]; raw = $raw }
    }
    $smart[$s.InstanceName] = $a
}
$predict = @{}; foreach ($p in Get-CimInstance -Namespace root\wmi MSStorageDriver_FailurePredictStatus -ErrorAction SilentlyContinue) { $predict[$p.InstanceName] = $p.PredictFailure }

$drives = foreach ($pd in Get-PhysicalDisk) {
    $r = $pd | Get-StorageReliabilityCounter -ErrorAction SilentlyContinue
    # the WMI instance name carries the model, cut to 16 characters
    $key = $smart.Keys | Where-Object { $_ -match [regex]::Escape(($pd.FriendlyName -replace '\s', '_').Substring(0, [Math]::Min(16, $pd.FriendlyName.Length))) } | Select-Object -First 1
    $a = if ($key) { $smart[$key] } else { @{} }
    $raw = { param($id) if ($a.ContainsKey($id)) { $a[$id].raw } else { $null } }
    # life left: NVMe/Windows wear, else Micron/Crucial 202 (% used), else the usual "life left" attributes' normalised value
    $life = if ($null -ne $r.Wear -and $pd.BusType -eq 'NVMe') { 100 - $r.Wear } elseif ($a.ContainsKey(202)) { 100 - [int]$a[202].raw } else { ($a[231], $a[233], $a[177], $a[169] | Where-Object { $_ } | Select-Object -First 1).cur }
    $letters = @($pd | Get-Disk | Get-Partition -ErrorAction SilentlyContinue | Where-Object DriveLetter | ForEach-Object { "$($_.DriveLetter):" })
    [pscustomobject]@{
        name = $pd.FriendlyName; serial = "$($pd.SerialNumber)".Trim(); media = "$($pd.MediaType)"; bus = "$($pd.BusType)"; letters = $letters
        health = "$($pd.HealthStatus)"; failing = [bool]($key -and $predict[$key])
        life = $life; temp = $r.Temperature; hours = $r.PowerOnHours
        reallocated = & $raw 5; pending = & $raw 197; uncorrectable = (& $raw 187) + (& $raw 198) + [int]$r.ReadErrorsUncorrected
        free = @($letters | ForEach-Object { $v = Get-Volume -DriveLetter $_[0]; [pscustomobject]@{ letter = $_; freeGB = [math]::Round($v.SizeRemaining / 1GB); sizeGB = [math]::Round($v.Size / 1GB) } })
    }
}

# What needs attention, worst first
$alerts = foreach ($d in $drives) {
    $n = if ($d.letters) { "Drive $($d.letters -join ' ')" } else { $d.name }
    $prev = $last[$d.serial]
    if ($d.failing -or $d.health -eq 'Unhealthy') { "$n is failing. Copy anything you want to keep to another drive now." }
    elseif ($d.pending -gt 0 -or $d.uncorrectable -gt 0) { "$n has sectors it can't read. Copy what you want to keep, and plan to replace it." }
    # a check that couldn't read SMART saved no count, and PowerShell takes 0 -gt `$null as true
    elseif ($prev -and $null -ne $d.reallocated -and $null -ne $prev.reallocated -and $d.reallocated -gt $prev.reallocated) { "$n is replacing worn sectors ($($d.reallocated) so far). Keep a backup." }
    elseif ($d.health -eq 'Warning') { "${n}: Windows reports a warning. Keep a backup." }
    elseif ($null -ne $d.life -and $d.life -le 10) { "$n is nearly worn out ($($d.life)% life left)." }
    elseif ($d.temp -ge 65) { "$n is running hot ($($d.temp) $([char]0xB0)C). Check the PC's airflow." }
    foreach ($f in $d.free) { if ($f.sizeGB -gt 0 -and $f.freeGB / $f.sizeGB -lt 0.05) { "$($f.letter) is almost full ($($f.freeGB) GB free)." } }
}

$now = Get-Date -Format s
@{ checked = $now; drives = @($drives) } | ConvertTo-Json -Depth 5 | Set-Content "$dir\drives.json" -Encoding UTF8
if (-not (Test-Path "$dir\history.csv")) { Set-Content "$dir\history.csv" 'time,drive,serial,health,life,temp,hours,reallocated,pending,uncorrectable' }
Add-Content "$dir\history.csv" ($drives | ForEach-Object { ($now, $_.name, $_.serial, $_.health, $_.life, $_.temp, $_.hours, $_.reallocated, $_.pending, $_.uncorrectable) -join ',' })
Set-Content "$dir\alert.txt" (@($alerts) | Select-Object -First 1) -Encoding UTF8

# Runs on the SOURCE pc. Stages everything the controller setup needs into
# C:\ProgramData\ControllerCapture and tars it to C:\ProgramData\ControllerCapture.tgz.
param(
    [Parameter(Mandatory)][string]$DesktopUser,
    [string]$Out = "$env:ProgramData\ControllerCapture",
    [bool]$IncludePlaynite = $true
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
$null = New-Item -ItemType Directory -Path $Out, "$Out\installers", "$Out\drivers", "$Out\tasks", "$Out\tasks\scripts", "$Out\reg"

$userProfile = Get-CimInstance Win32_UserProfile | Where-Object { $_.LocalPath -like "*\$DesktopUser" } | Select-Object -First 1
if (-not $userProfile) { throw "No Windows profile found for user '$DesktopUser'" }
$profileDir = $userProfile.LocalPath

$m = [ordered]@{
    computer   = $env:COMPUTERNAME
    capturedAt = (Get-Date).ToString('s')
    desktopUser = $DesktopUser
    profileDir = $profileDir
    warnings   = @()
}

# Native tools (reg, pnputil, HidHideCLI, tar) write to stderr; with ErrorActionPreference=Stop that would abort
# the script, so run them with Continue and check $LASTEXITCODE where it matters.
function Invoke-Native([scriptblock]$Block) {
    $prev = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try { & $Block } finally { $ErrorActionPreference = $prev }
}

function Copy-Tree($from, $to, [string[]]$excludeDirs = @()) {
    $rcArgs = @($from, $to, '/E', '/R:1', '/W:1', '/NP', '/NFL', '/NDL', '/NJH', '/NJS')
    if ($excludeDirs) { $rcArgs += "/XD"; $rcArgs += $excludeDirs }
    Invoke-Native { & robocopy @rcArgs | Out-Null }
    if ($LASTEXITCODE -ge 8) { throw "robocopy $from -> $to failed ($LASTEXITCODE)" }
}

# ---------- snapshot of C: so files held open by running apps (Playnite library, settings) copy cleanly ----------
$shadow = $null; $shadowLink = "$env:ProgramData\ControllerCaptureShadow"
function Remove-Shadow {
    if (Test-Path $shadowLink) { Invoke-Native { cmd /c rmdir "$shadowLink" 2>&1 | Out-Null } }
    if ($script:shadow) { try { $script:shadow.Delete() } catch { }; $script:shadow = $null }
}
trap { Remove-Shadow; break }
Remove-Shadow
try {
    $r = (Get-WmiObject -List Win32_ShadowCopy).Create('C:\', 'ClientAccessible')
    if ($r.ReturnValue -eq 0) {
        $shadow = Get-WmiObject Win32_ShadowCopy | Where-Object ID -eq $r.ShadowID
        Invoke-Native { cmd /c mklink /d "$shadowLink" "$($shadow.DeviceObject)\" 2>&1 | Out-Null }
    } else { $m.warnings += "Snapshot not available (code $($r.ReturnValue)); copying live files" }
} catch { $m.warnings += "Snapshot not available ($($_.Exception.Message)); copying live files" }
function Snap($path) { if ($shadow -and (Test-Path $shadowLink) -and $path -like 'C:\*') { $shadowLink + $path.Substring(2) } else { $path } }

# ---------- installed software (for reference / report) ----------
$un = 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*',
      'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*',
      "Registry::HKEY_USERS\$($userProfile.SID)\Software\Microsoft\Windows\CurrentVersion\Uninstall\*"
$m.software = @(Get-ItemProperty $un -ErrorAction SilentlyContinue |
    Where-Object { $_.DisplayName -match 'HidHide|ViGEm|DS4|Joyx|Xbox|xone|Controller|Desktop Runtime' } |
    Select-Object DisplayName, DisplayVersion, Publisher, InstallLocation)

# ---------- DS4Windows ----------
$ds4exe = Get-Process DS4Windows -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty Path
if (-not $ds4exe) {
    $roots = @("$env:ProgramFiles\DS4Windows", "${env:ProgramFiles(x86)}\DS4Windows", "$profileDir\Downloads",
               "$profileDir\Desktop", "$profileDir\Documents", "$profileDir\AppData\Local", 'C:\Tools', 'C:\Apps')
    $ds4exe = $roots | Where-Object { Test-Path $_ } |
        ForEach-Object { Get-ChildItem $_ -Filter DS4Windows.exe -Recurse -Depth 3 -ErrorAction SilentlyContinue } |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if ($ds4exe) {
    $ds4dir = Split-Path $ds4exe
    Copy-Tree $ds4dir "$Out\DS4Windows\program" @('Logs')
    $appData = "$profileDir\AppData\Roaming\DS4Windows"
    if (Test-Path $appData) { Copy-Tree (Snap $appData) "$Out\DS4Windows\appdata" @('Logs') }
    $rc = Get-ChildItem $ds4dir -Filter '*.runtimeconfig.json' | Select-Object -First 1
    $fw = $null
    if ($rc) {
        $j = Get-Content $rc.FullName -Raw | ConvertFrom-Json
        $fw = @($j.runtimeOptions.framework) + @($j.runtimeOptions.frameworks) | Where-Object { $_ } |
              Where-Object { $_.name -eq 'Microsoft.WindowsDesktop.App' } | Select-Object -First 1
    }
    $m.ds4 = [ordered]@{
        exe            = $ds4exe
        installDir     = $ds4dir
        hasAppData     = (Test-Path $appData)
        version        = (Get-Item $ds4exe).VersionInfo.ProductVersion
        dotnetDesktop  = if ($fw) { $fw.version } else { $null }
    }
} else {
    $m.ds4 = $null; $m.warnings += 'DS4Windows.exe not found'
}

# ---------- HidHide ----------
$hhCli = "$env:ProgramFiles\Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe"
if (Test-Path $hhCli) {
    $appOut = @(Invoke-Native { & $hhCli --app-list 2>&1 } | ForEach-Object { "$_" })
    $devOut = @(Invoke-Native { & $hhCli --dev-list 2>&1 } | ForEach-Object { "$_" })
    $apps = @($appOut | Select-String -AllMatches '[A-Za-z]:\\[^"\r\n]+?\.exe' | ForEach-Object { $_.Matches.Value } | Select-Object -Unique)
    $devs = @($devOut | Select-String -AllMatches '(HID|USB|BTHENUM|BTHLEDEVICE)\\[^"\s]+' | ForEach-Object { $_.Matches.Value } | Select-Object -Unique)
    # VID/PID pairs so the target can hide the same controller models, whatever port/serial they show up on
    $ids = foreach ($d in $devs) {
        if ($d -match 'VID[_&](?:0002)?([0-9A-Fa-f]{4}).*?PID[_&]([0-9A-Fa-f]{4})') { "$($Matches[1].ToUpper()):$($Matches[2].ToUpper())" }
    }
    $params = Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\HidHide\Parameters' -ErrorAction SilentlyContinue
    $m.hidhide = [ordered]@{
        apps       = $apps
        devices    = $devs
        vidPids    = @($ids | Select-Object -Unique)
        rawAppList = $appOut
        rawDevList = $devOut
        cloaked    = if ($params -and $null -ne $params.Active) { [bool]$params.Active } else { $true }
    }
} else {
    $m.hidhide = $null; $m.warnings += 'HidHide not installed on source'
}

# ---------- third-party controller drivers (xbox etc.) ----------
# HidHide/ViGEm are skipped: their own installers handle those drivers on the target.
$m.drivers = @()
$drivers = Get-WindowsDriver -Online | Where-Object {
    ($_.OriginalFileName + ' ' + $_.ProviderName + ' ' + $_.ClassName) -match 'xbox|xone|xusb|xinput|gip|dc1|gamepad|controller|joyx|ds4|dualsense|8bitdo' -and
    ($_.OriginalFileName + ' ' + $_.ProviderName) -notmatch 'hidhide|vigem|nefarius'
}
foreach ($d in $drivers) {
    $name = [IO.Path]::GetFileNameWithoutExtension($d.OriginalFileName) + '_' + $d.Version
    $dest = "$Out\drivers\$name"
    $null = New-Item -ItemType Directory -Path $dest -Force
    Invoke-Native { & pnputil /export-driver $d.Driver $dest 2>&1 | Out-Null }
    $m.drivers += [ordered]@{ folder = $name; inf = [IO.Path]::GetFileName($d.OriginalFileName); provider = $d.ProviderName; class = $d.ClassName; version = $d.Version }
}

# ---------- JoyXoff ----------
$jxSvc = Get-CimInstance Win32_Service -Filter "Name='JoyXoffSvc'" -ErrorAction SilentlyContinue
$jxDir = "${env:ProgramFiles(x86)}\Joyxoff"
if ($jxSvc -or (Test-Path $jxDir)) {
    if (Test-Path $jxDir) { Copy-Tree $jxDir "$Out\Joyxoff\program" }
    $null = New-Item -ItemType Directory "$Out\Joyxoff\data" -Force
    Get-ChildItem (Snap "$env:ProgramData\Joyxoff") -File -ErrorAction SilentlyContinue | Copy-Item -Destination "$Out\Joyxoff\data"
    foreach ($k in 'HKLM\SOFTWARE\WOW6432Node\Joyxoff', 'HKLM\SOFTWARE\Joyxoff') {
        if (Test-Path "Registry::$k") { Invoke-Native { & reg export $k "$Out\reg\$($k -replace '[\\ ]','_').reg" /y 2>&1 | Out-Null } }
    }
    $inst = Get-ChildItem "$env:ProgramData\Joyxoff\Downloads", "$profileDir\Downloads", "$profileDir\Desktop" -Recurse -Depth 2 -Include '*joyx*.exe', '*joyx*.msi' -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
    $instArgs = $null
    if ($inst) {
        Copy-Item $inst.FullName "$Out\installers\"
        if ($inst.Extension -eq '.msi') { $instArgs = '/qn /norestart' }
        else {
            $head = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($inst.FullName))
            if ($head -match 'Inno Setup') { $instArgs = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-' }
            elseif ($head -match 'Nullsoft') { $instArgs = '/S' }
        }
    } else { $m.warnings += 'No JoyXoff installer found in Downloads/Desktop; target will use folder copy + service registration' }
    $m.joyxoff = [ordered]@{
        installer     = if ($inst) { $inst.Name } else { $null }
        installerArgs = $instArgs
        programDir    = $jxDir
        service       = if ($jxSvc) { [ordered]@{ name = $jxSvc.Name; displayName = $jxSvc.DisplayName; pathName = $jxSvc.PathName; startMode = $jxSvc.StartMode; startName = $jxSvc.StartName } } else { $null }
    }
} else {
    $m.joyxoff = $null; $m.warnings += 'JoyXoff not installed on source'
}

# ---------- album screensaver settings (album link + hidden photos; the program itself ships in files/apps) ----------
$asDir = "$env:ProgramData\AlbumScreensaver"
if (Test-Path "$asDir\config.ini") {
    $null = New-Item -ItemType Directory "$Out\AlbumScreensaver" -Force
    Copy-Item (Snap "$asDir\config.ini"), (Snap "$asDir\hidden.txt") "$Out\AlbumScreensaver\" -ErrorAction SilentlyContinue
    $m.albumScreensaver = $true
} else { $m.albumScreensaver = $false }

# ---------- Playnite (program + data, including the AddNuvio/AddNuvioDeck/AddLongshot extensions) ----------
$m.playnite = $null
$pnProg = "$profileDir\AppData\Local\Playnite"; $pnData = "$profileDir\AppData\Roaming\Playnite"
if ($IncludePlaynite -and (Test-Path "$pnProg\Playnite.DesktopApp.exe")) {
    Copy-Tree (Snap $pnProg) "$Out\Playnite\program"
    Copy-Tree (Snap $pnData) "$Out\Playnite\data" @('cache', 'browsercache', 'Temp')
    Get-ChildItem "$Out\Playnite\data" -Filter *.log -File | Remove-Item -Force
    $m.playnite = [ordered]@{ version = (Get-Item "$pnProg\Playnite.DesktopApp.exe").VersionInfo.ProductVersion }
}

# ---------- logon shortcuts in the Startup folder (Playnite, DS4Windows, ...) ----------
$m.startup = @()
$sh = New-Object -ComObject WScript.Shell
foreach ($l in Get-ChildItem "$profileDir\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup" -Filter *.lnk -ErrorAction SilentlyContinue) {
    $k = $sh.CreateShortcut($l.FullName)
    if ($k.TargetPath -match 'Playnite|DS4Windows|Joyx|Nuvio') {
        $m.startup += [ordered]@{ name = $l.Name; target = $k.TargetPath; arguments = $k.Arguments; workingDir = $k.WorkingDirectory }
    }
}

# ---------- NuvioDeck (settings incl. sign-in; the app itself is installed fresh from GitHub) ----------
$m.nuviodeck = $null
$ndData = "$profileDir\AppData\Roaming\NuvioDeck"
if (Test-Path 'C:\Program Files\NuvioDeck\NuvioDeck.exe') {
    if (Test-Path $ndData) { Copy-Tree (Snap $ndData) "$Out\NuvioDeck\appdata" }
    $m.nuviodeck = [ordered]@{ version = (Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue | Where-Object DisplayName -eq 'NuvioDeck' | Select-Object -First 1).DisplayVersion; hasAppData = (Test-Path $ndData) }
}

# ---------- surround sound (encoder settings only; the software is downloaded fresh) ----------
$m.audio = $null
# read the settings of whichever encoder the logon task actually runs
$encTask = Get-ScheduledTask -TaskName 'Surround Encoder' -ErrorAction SilentlyContinue
$encDir = if ($encTask) { Split-Path $encTask.Actions[0].Execute } else { "$env:ProgramData\SurroundEncoder\enc" }
$encConf = Join-Path $encDir 'virtual-ac3-encoder.conf'
if (Test-Path $encConf) {
    $kv = @{}; Get-Content $encConf | Where-Object { $_ -match '^\s*([a-z_]+)\s*=\s*(.*)$' } | ForEach-Object { $kv[$Matches[1]] = $Matches[2].Trim() }
    $m.audio = [ordered]@{ bitrate = $kv['bitrate']; upmix = $kv['upmix']; output = $kv['out'] }
}

# ---------- logon scheduled tasks (e.g. "Start Controller Support") ----------
$m.tasks = @()
# (tasks this playbook creates itself - cursor hide, surround encoder/guard - are re-made from source, not copied)
$tasks = Get-ScheduledTask | Where-Object { $_.TaskPath -notlike '\Microsoft\*' -and $_.TaskName -match 'Controller|DS4|Joyx|Gamepad' -and $_.TaskName -notmatch 'HidHide_Updater' }
foreach ($t in $tasks) {
    $file = ($t.TaskName -replace '[^\w\-]', '_') + '.xml'
    Export-ScheduledTask -TaskName $t.TaskName -TaskPath $t.TaskPath | Set-Content "$Out\tasks\$file" -Encoding Unicode
    $scripts = @()
    foreach ($a in $t.Actions) {
        $text = "$($a.Execute) $($a.Arguments)"
        foreach ($p in ([regex]::Matches($text, '[A-Za-z]:\\[^"<>|*?\r\n]+?\.(ps1|bat|cmd|vbs|ahk|lnk)') | ForEach-Object Value | Select-Object -Unique)) {
            if (Test-Path $p) {
                $s = ($p -replace '[:\\ ]', '_')
                Copy-Item $p "$Out\tasks\scripts\$s"
                $scripts += [ordered]@{ path = $p; stored = $s }
            }
        }
    }
    $m.tasks += [ordered]@{ name = $t.TaskName; path = $t.TaskPath; file = $file; scripts = $scripts }
}

Remove-Shadow

[IO.File]::WriteAllText("$Out\manifest.json", ($m | ConvertTo-Json -Depth 6), (New-Object Text.UTF8Encoding $false))

$tgz = "$Out.tgz"
if (Test-Path $tgz) { Remove-Item $tgz -Force }
Invoke-Native { & tar.exe -czf $tgz -C (Split-Path $Out) (Split-Path $Out -Leaf) 2>&1 | Out-Null }
if ($LASTEXITCODE -ne 0) { throw "tar failed ($LASTEXITCODE)" }

[pscustomobject]@{
    bundle = $tgz; sizeMB = [math]::Round((Get-Item $tgz).Length / 1MB); warnings = $m.warnings
    ds4 = $m.ds4.installDir; drivers = @($m.drivers | ForEach-Object folder); tasks = @($m.tasks | ForEach-Object name)
    joyxoffInstaller = $m.joyxoff.installer; playnite = $m.playnite.version; nuviodeck = $m.nuviodeck.version
    startup = @($m.startup | ForEach-Object name); audio = $m.audio; albumScreensaver = $m.albumScreensaver
}

# Helpers shared by setup.ps1 and the steps (Windows PowerShell 5.1).
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$Data  = 'C:\ProgramData\my-console'
$Cache = "$Data\cache"
$Run   = @{ Changed = $false; Skipped = $null; Reboot = $false; Results = New-Object System.Collections.ArrayList; Notes = New-Object System.Collections.ArrayList }

function Say([string]$m, [string]$Color = 'Gray') { Write-Host $m -ForegroundColor $Color }
function Changed { $Run.Changed = $true }
function Skip([string]$Why) { $Run.Skipped = $Why }
function Note([string]$m) { [void]$Run.Notes.Add($m) }

function Step([string]$StepName, [scriptblock]$StepBody) {
    $Run.Changed = $false; $Run.Skipped = $null
    Write-Host ("{0,-46}" -f $StepName) -NoNewline
    try {
        $stepOut = (@(& $StepBody) | Where-Object { $_ -ne $null } | ForEach-Object { "$_" }) -join '; '
        $stepStatus = if ($Run.Skipped) { 'skipped' } elseif ($Run.Changed) { 'changed' } else { 'ok' }
        if ($Run.Skipped) { $stepOut = $Run.Skipped }
    } catch {
        $stepStatus = 'FAILED'; $stepOut = $_.Exception.Message
    }
    $stepColor = @{ ok = 'DarkGray'; changed = 'Green'; skipped = 'DarkYellow'; FAILED = 'Red' }[$stepStatus]
    Write-Host $stepStatus -ForegroundColor $stepColor -NoNewline
    if ($stepOut) { Write-Host "  $stepOut" -ForegroundColor DarkGray } else { Write-Host '' }
    [void]$Run.Results.Add([pscustomobject]@{ Step = $StepName; Status = $stepStatus; Detail = $stepOut })
}

function Get-Sha256([string]$Path) { (Get-FileHash $Path -Algorithm SHA256).Hash.ToLower() }

# Download to the cache, verified against a sha256 and/or the publisher's code signature.
function Get-Download([string]$Url, [string]$Name, [string]$Sha256 = '', [string]$Signer = '', [string]$Agent = 'my-console') {
    $dest = Join-Path $Cache $Name
    if (-not (Test-Path $dest) -or ($Sha256 -and (Get-Sha256 $dest) -ne $Sha256.ToLower())) {
        Invoke-WebRequest -Uri $Url -OutFile "$dest.part" -UseBasicParsing -UserAgent $Agent
        if ($Sha256 -and (Get-Sha256 "$dest.part") -ne $Sha256.ToLower()) { Remove-Item "$dest.part"; throw "checksum mismatch for $Name" }
        Move-Item "$dest.part" $dest -Force
    }
    if ($Signer) {
        $sig = Get-AuthenticodeSignature $dest
        if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch $Signer) { Remove-Item $dest; throw "$Name is not signed by $Signer" }
    }
    $dest
}

# Only admins and SYSTEM may change it (setup runs what's inside as admin); users may read, and write the files named.
function Protect-Dir([string]$Path, [string[]]$UserFiles = @()) {
    New-Item -ItemType Directory $Path -Force | Out-Null
    & icacls $Path /setowner '*S-1-5-32-544' /T /C /Q | Out-Null   # a user who made the folder first could rewrite its rules
    & icacls $Path /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-32-545:(OI)(CI)RX' /C /Q | Out-Null
    & icacls "$Path\*" /reset /T /C /Q 2>&1 | Out-Null
    foreach ($f in $UserFiles) {
        if (-not (Test-Path "$Path\$f")) { New-Item "$Path\$f" -ItemType File | Out-Null }
        & icacls "$Path\$f" /grant '*S-1-5-32-545:M' /C /Q | Out-Null
    }
    Add-Undo @{ dir = $Path }
}

# GitHub release asset matching a regex: the release pinned in settings (tag, sha256), else the latest with GitHub's digest.
function Get-GitHubAsset([string]$Repo, [string]$Pattern) {
    $pin = $Cfg.pinned.$Repo
    $h = @{ 'User-Agent' = 'my-console'; Accept = 'application/vnd.github+json' }
    if ($env:GITHUB_TOKEN) { $h.Authorization = "Bearer $env:GITHUB_TOKEN" }   # CI runners share an IP and hit the anonymous limit
    $r = Invoke-RestMethod "https://api.github.com/repos/$Repo/releases/$(if ($pin) { "tags/$($pin[0])" } else { 'latest' })" -Headers $h
    $a = @($r.assets | Where-Object { $_.name -match $Pattern }) | Select-Object -First 1
    if (-not $a) { throw "no asset matching $Pattern in $Repo $($r.tag_name)" }
    $sha = if ($pin) { $pin[1] } else { "$($a.digest)" -replace '^sha256:', '' }
    [pscustomobject]@{ Url = $a.browser_download_url; Name = $a.name; Sha256 = $sha; Version = $r.tag_name }
}

# Exit codes don't stop a script on their own.
function Exec { & $args[0] @($args | Select-Object -Skip 1); if ($LASTEXITCODE) { throw "$(Split-Path $args[0] -Leaf) exited with $LASTEXITCODE" } }

# Which pinned installer (sha256) each app came from, so a new pin installs over the old version.
# An app installed before this was recorded, or one that isn't pinned, counts as current.
function Test-Installed([string]$Path, [string]$Sha256) {
    if (-not (Test-Path $Path)) { return $false }
    if (-not $Sha256) { return $true }
    $have = (Get-Installed).$Path
    if (-not $have) { Set-Installed $Path $Sha256; return $true }
    $have -eq $Sha256
}
function Get-PinSha([string]$Repo) { $p = $Cfg.pinned.$Repo; if ($p) { $p[1] } }
function Get-Installed { $f = "$Data\installed.json"; if (Test-Path $f) { Get-Content $f -Raw | ConvertFrom-Json } else { [pscustomobject]@{} } }
function Set-Installed([string]$Path, [string]$Sha256) {
    $m = Get-Installed; $m | Add-Member $Path $Sha256 -Force
    $m | ConvertTo-Json | Set-Content "$Data\installed.json"
}

function Install-Exe([string]$Path, [string]$Arguments) {
    $p = Start-Process $Path -ArgumentList $Arguments -Wait -PassThru
    if ($p.ExitCode -eq 3010) { $Run.Reboot = $true } elseif ($p.ExitCode -ne 0) { throw "$(Split-Path $Path -Leaf) exited with $($p.ExitCode)" }
    Changed
}

# Run something as the console user in their session (per-user installers, things that refuse to run elevated).
function Invoke-AsUser([string]$Exe, [string]$Arguments = '', [int]$TimeoutSec = 600) {
    if (-not (Get-Process explorer, ConsoleIntro, Playnite.DesktopApp, Playnite.FullscreenApp -IncludeUserName -ErrorAction SilentlyContinue |
              Where-Object { $_.UserName -like "*\$($User.Name)" })) { throw "$($User.Name) must be signed in for this step" }
    $n = "my-console-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
    $a = if ($Arguments) { New-ScheduledTaskAction -Execute $Exe -Argument $Arguments } else { New-ScheduledTaskAction -Execute $Exe }
    $p = New-ScheduledTaskPrincipal -UserId $User.Account -LogonType Interactive
    Register-ScheduledTask -TaskName $n -Action $a -Principal $p -Force | Out-Null
    try {
        Start-ScheduledTask $n; Start-Sleep 2
        $t = 0; while ((Get-ScheduledTask $n).State -eq 'Running' -and $t -lt $TimeoutSec) { Start-Sleep 2; $t += 2 }
        (Get-ScheduledTaskInfo $n).LastTaskResult
    } finally { Unregister-ScheduledTask $n -Confirm:$false }
}

# The user's registry (HKCU) whether or not they are signed in: & { param($U) ... } gets 'Registry::HKEY_USERS\...'.
function Use-UserHive([scriptblock]$HiveBody) {
    $hive = "HKEY_USERS\$($User.Sid)"; $loaded = Test-Path "Registry::$hive"
    if (-not $loaded) {
        $hive = 'HKEY_USERS\my-console'
        & reg.exe load $hive "$($User.Profile)\NTUSER.DAT" 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "could not load $($User.Name)'s registry" }
    }
    try { & $HiveBody "Registry::$hive" } finally { if (-not $loaded) { [gc]::Collect(); & reg.exe unload $hive 2>&1 | Out-Null } }
}

# What setup changed, oldest first, for tools\undo.ps1 to put back in reverse.
function Add-Undo([hashtable]$Entry) {
    $line = $Entry | ConvertTo-Json -Compress
    $f = "$Data\undo.jsonl"
    if (-not ((Test-Path $f) -and (Select-String -Path $f -Pattern $line -SimpleMatch -Quiet))) { Add-Content $f $line }
}

function Set-Reg([string]$Path, [string]$Name, $Value, [string]$Type = 'DWord') {
    if (-not (Test-Path $Path)) { New-Item $Path -Force | Out-Null }
    $cur = (Get-ItemProperty $Path -Name $Name -ErrorAction SilentlyContinue).$Name
    if ($null -ne $cur -and "$cur" -eq "$Value") { return }
    $kind = if ($null -ne $cur) { "$((Get-Item $Path).GetValueKind($Name))" }
    Add-Undo @{ reg = $Path -replace '^Registry::HKEY_USERS\\my-console', "Registry::HKEY_USERS\$($User.Sid)"; name = $Name; old = $cur; type = $kind }
    Set-ItemProperty $Path -Name $Name -Value $Value -Type $Type; Changed
}

# Copy a file or folder; marks the step changed only when something differed.
function Copy-Changed([string]$Src, [string]$Dest) {
    if (Test-Path $Src -PathType Container) {
        & robocopy $Src $Dest /E /R:1 /W:1 /NP /NJH /NJS /NFL /NDL | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "copy $Src failed ($LASTEXITCODE)" }
        if ($LASTEXITCODE -band 1) { Changed }   # 2 only means the copy has files of its own
        return
    }
    if (-not (Test-Path $Dest) -or (Get-Sha256 $Src) -ne (Get-Sha256 $Dest)) {
        New-Item -ItemType Directory (Split-Path $Dest) -Force | Out-Null
        Copy-Item $Src $Dest -Force; Changed
    }
}

# Build a C# helper with the compiler that ships with Windows; rebuilt only when its source changes.
function Build-CSharp([string]$Src, [string]$Out, [string[]]$Refs = @(), [string]$Target = 'winexe', [string[]]$Extra = @()) {
    $stamp = "$Out.sha256"; $h = Get-Sha256 $Src
    if ((Test-Path $Out) -and (Get-Content $stamp -ErrorAction SilentlyContinue) -eq $h) { return }
    New-Item -ItemType Directory (Split-Path $Out) -Force | Out-Null
    # a running copy keeps going; the new build is used from its next start
    if (Test-Path $Out) { Remove-Item "$Out.old" -Force -ErrorAction SilentlyContinue; Move-Item $Out "$Out.old" -Force }
    $fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $o = & "$fw\csc.exe" /nologo /optimize "/target:$Target" "/out:$Out" @($Refs | ForEach-Object { "/r:$_" }) @Extra $Src 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "compile $(Split-Path $Src -Leaf) failed: $o" }
    Set-Content $stamp $h; Changed
}

# A task's description holds a hash of its definition, so any change to it (delay, triggers, limits) re-registers it.
function Get-TaskHash($Task) {
    $b = [Text.Encoding]::UTF8.GetBytes(($Task | Export-ScheduledTask))
    -join ([Security.Cryptography.SHA256]::Create().ComputeHash($b)[0..7] | ForEach-Object { $_.ToString('x2') })
}

# A task that starts at the user's sign-in.
function Set-LogonTask([string]$Name, [string]$Exe, [string]$Arguments = '', [int]$DelaySec = 0, [switch]$Highest, [string]$WorkDir = '') {
    $a = New-ScheduledTaskAction -Execute $Exe -Argument ($(if ($Arguments) { $Arguments } else { ' ' })) -WorkingDirectory ($(if ($WorkDir) { $WorkDir } else { Split-Path $Exe }))
    $t = New-ScheduledTaskTrigger -AtLogOn -User $User.Account
    if ($DelaySec) { $t.Delay = "PT$($DelaySec)S" }
    $p = New-ScheduledTaskPrincipal -UserId $User.Account -LogonType Interactive -RunLevel ($(if ($Highest) { 'Highest' } else { 'Limited' }))
    $s = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    $task = New-ScheduledTask -Action $a -Trigger $t -Principal $p -Settings $s
    $h = Get-TaskHash $task
    if ((Get-ScheduledTask -TaskName $Name -ErrorAction SilentlyContinue).Description -eq $h) { return }
    $task.Description = $h; Add-Undo @{ task = $Name }
    Register-ScheduledTask -TaskName $Name -InputObject $task -Force | Out-Null
    Changed
}

# A SYSTEM task that signed-in users may start (not change), for things launched from Playnite.
function Set-SystemTask([string]$Name, [string]$Script, [object[]]$Triggers = @(), [int]$Minutes = 10) {
    $arg = "-NoProfile -ExecutionPolicy Bypass -File `"$Script`""
    $a = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument $arg -WorkingDirectory (Split-Path $Script)
    $p = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
    $s = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Minutes $Minutes) -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    $task = if ($Triggers) { New-ScheduledTask -Action $a -Trigger $Triggers -Principal $p -Settings $s } else { New-ScheduledTask -Action $a -Principal $p -Settings $s }
    $h = Get-TaskHash $task
    if ((Get-ScheduledTask -TaskName $Name -ErrorAction SilentlyContinue).Description -eq $h) { return }
    $task.Description = $h; Add-Undo @{ task = $Name }
    $svc = New-Object -ComObject Schedule.Service; $svc.Connect()
    $svc.GetFolder('\').RegisterTask($Name, ($task | Export-ScheduledTask), 6, 'SYSTEM', $null, 5, 'D:(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;AU)') | Out-Null
    Changed
}

function Add-ToAdmins([string]$Name) {
    $g = ([Security.Principal.SecurityIdentifier]'S-1-5-32-544').Translate([Security.Principal.NTAccount]).Value.Split('\')[-1]
    try { if (([ADSI]"WinNT://./$g,group").IsMember("WinNT://$env:COMPUTERNAME/$Name")) { return } } catch { }   # asked first: a caught error still lands in the log
    try { Add-LocalGroupMember -SID 'S-1-5-32-544' -Member $Name -ErrorAction Stop; Changed }
    catch { if ($_.Exception.GetType().Name -ne 'MemberExistsException') { throw } }
}

function Stop-App([string[]]$Names) {
    $p = Get-Process $Names -ErrorAction SilentlyContinue
    if ($p) { $p | Stop-Process -Force; Start-Sleep 2 }
}

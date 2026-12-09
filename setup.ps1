# my-console setup: turns this PC into a living-room console. Run setup.cmd (it asks for admin rights).
#   setup.cmd                 set up, or bring an existing setup up to date (safe to re-run)
#   setup.cmd -Configure      answer the personal questions again
#   setup.cmd -Only sound     run only the steps whose file name matches (see steps\)
#   setup.cmd -ForceSettings  restore the snapshot's profiles and library again
# Your own settings.json and assets\ (intro.frames, bootlogo.png, media\) can live in a private folder or repo:
# setup imports private\ next to this script, or the folder given with -Private.
param([switch]$Configure, [switch]$Unattended, [string[]]$Only, [switch]$ForceSettings, [string]$Private = "$PSScriptRoot\private")
. "$PSScriptRoot\lib\common.ps1"

if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')) { throw 'Run setup.cmd (it needs admin rights).' }
if (-not (Test-Path $Data)) {
    Say 'Making a System Restore point first...' Cyan
    try { Enable-ComputerRestore "$env:SystemDrive\"; Checkpoint-Computer 'Before my-console' MODIFY_SETTINGS }
    catch { Say "No restore point ($_). tools\undo.ps1 still works." Yellow }
}
Protect-Dir $Data
New-Item -ItemType Directory "$Data\logs", "$Data\assets", $Cache -Force | Out-Null
Start-Transcript "$Data\logs\setup-$(Get-Date -Format yyyyMMdd-HHmmss).log" | Out-Null

# Keep a copy of this release where updates and the Playnite tiles can find it.
$Root = "$Data\app"
if ($PSScriptRoot -ne $Root) { & robocopy $PSScriptRoot $Root /MIR /R:1 /W:1 /NP /NJH /NJS /NFL /NDL /XD .git private files\captured /XF captured.tgz | Out-Null }
$Version = (Get-Content "$Root\VERSION" -ErrorAction SilentlyContinue) -join ''

# ---- settings: defaults.psd1 < settings.json (from the private folder when there is one)
if (Test-Path $Private) {
    if (Test-Path "$Private\assets") { & robocopy "$Private\assets" "$Data\assets" /E /R:1 /W:1 /NP /NJH /NJS /NFL /NDL | Out-Null }
    if (Test-Path "$Private\media.json") { Copy-Item "$Private\media.json" "$Data\media.json" -Force }
    if (Test-Path "$Private\joyxoff") { & robocopy "$Private\joyxoff" "$Data\joyxoff" /MIR /R:1 /W:1 /NP /NJH /NJS /NFL /NDL | Out-Null }
}
$Cfg = Import-PowerShellDataFile "$Root\defaults.psd1"
# private\settings.json is the source when there is one (-Configure saves there); the copy in $Data is for updates
$settingsFile = if (Test-Path "$Private\settings.json") { "$Private\settings.json" } else { "$Data\settings.json" }
$saved = if (Test-Path $settingsFile) { Get-Content $settingsFile -Raw | ConvertFrom-Json } else { $null }
if ($saved) { foreach ($p in $saved.PSObject.Properties) { $Cfg[$p.Name] = $p.Value } }

function Ask([string]$Key, [string]$Prompt, [switch]$YesNo) {
    $cur = $Cfg[$Key]
    if ($YesNo) {
        $v = Read-Host "$Prompt [$(if ($cur) { 'Y/n' } else { 'y/N' })]"
        if ($v) { $Cfg[$Key] = $v -match '^(y|yes)$' }
    } else {
        $v = Read-Host "$Prompt [$(if ($cur) { $cur } else { 'blank' })]"
        if ($v -eq '-') { $Cfg[$Key] = '' } elseif ($v) { $Cfg[$Key] = $v.Trim('"') }
    }
}
function Ask-Asset([string]$Key, [string]$File, [string]$Prompt) {
    $have = Test-Path "$Data\assets\$File"
    $v = Read-Host "$Prompt [$(if ($have) { "keep current, - removes it" } else { 'none' })]"
    if ($v -eq '-') { Remove-Item "$Data\assets\$File" -ErrorAction SilentlyContinue }
    elseif ($v) { Copy-Item $v.Trim('"') "$Data\assets\$File" -Force }
    $Cfg[$Key] = Test-Path "$Data\assets\$File"
}
if (-not $Unattended -and ($Configure -or -not $saved)) {
    Say "`nmy-console $Version - a few questions (Enter keeps the value in brackets, - clears it)" Cyan
    if (-not $Cfg.user) { $Cfg.user = $env:USERNAME }
    Ask user 'Account that signs in at the TV'
    do { Ask controller 'Controller: playstation (PS4/PS5/Switch) or xbox (any XInput pad)' } until ($Cfg.controller -in 'playstation', 'xbox')
    Ask console_name 'Name on the Playnite profile, e.g. Living Room'
    Ask album_link 'Google Photos shared album link for the screensaver'
    Ask-Asset intro intro.frames 'Boot intro frames file (see files\apps\ConsoleIntro.cs)'
    Ask-Asset boot_logo bootlogo.png 'Boot logo PNG'
    Ask autologon 'Sign in automatically, no password? (anyone at the PC gets in; a blank password never works over the network)' -YesNo
    Ask console_admin 'Make it an administrator, so admin prompts can be approved from the couch?' -YesNo
    Ask block_windows_updates 'Turn off Windows Update (a console that never restarts itself)?' -YesNo
    Ask rustdesk 'Install RustDesk for remote access?' -YesNo
    Ask ssh_key 'SSH from another computer: paste a public key or its file path (blank = no SSH)'
    if ($Cfg.ssh_key -and (Test-Path $Cfg.ssh_key)) { $Cfg.ssh_key = (Get-Content $Cfg.ssh_key -Raw).Trim() }
    Ask snapshot 'Snapshot (captured.tgz) with your own Playnite library and profiles'
    $keep = 'user', 'controller', 'autologon', 'console_admin', 'console_name', 'album_link', 'intro', 'boot_logo', 'block_windows_updates', 'rustdesk', 'ssh_key', 'snapshot'
    $out = [ordered]@{}; if ($saved) { foreach ($p in $saved.PSObject.Properties) { $out[$p.Name] = $p.Value } }
    foreach ($k in $keep) { $out[$k] = $Cfg[$k] }
    $out | ConvertTo-Json | Set-Content $settingsFile -Encoding UTF8
    Say "Saved $settingsFile`n"
}
if ($settingsFile -ne "$Data\settings.json") { Copy-Item $settingsFile "$Data\settings.json" -Force }

# ---- the console user
$name = if ($Cfg.user) { $Cfg.user } else { $env:USERNAME }
$prof = Get-CimInstance Win32_UserProfile | Where-Object { $_.LocalPath -like "*\$name" } | Select-Object -First 1
if (-not $prof) { throw "$name has no profile on this PC yet. Sign in as $name once, then run setup again." }
$User = [pscustomobject]@{ Name = $name; Account = "$env:COMPUTERNAME\$name"; Sid = $prof.SID; Profile = $prof.LocalPath }
$Local = "$($User.Profile)\AppData\Local"; $Roaming = "$($User.Profile)\AppData\Roaming"

# ---- optional snapshot (tools\capture.ps1): restored once per PC so changes made here are kept
$M = $null; $Snap = "$Data\snapshot\ControllerCapture"
if ($Cfg.snapshot -and (Test-Path $Cfg.snapshot)) {
    $h = Get-Sha256 $Cfg.snapshot
    if ((Get-Content "$Data\snapshot\source.sha256" -ErrorAction SilentlyContinue) -ne $h -or -not (Test-Path "$Snap\manifest.json")) {
        Say 'Unpacking the snapshot...'
        Remove-Item "$Data\snapshot" -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory "$Data\snapshot" | Out-Null
        & tar.exe -xzf $Cfg.snapshot -C "$Data\snapshot"; if ($LASTEXITCODE) { throw "could not unpack $($Cfg.snapshot)" }
        Set-Content "$Data\snapshot\source.sha256" $h
    }
    $M = Get-Content "$Snap\manifest.json" -Raw | ConvertFrom-Json
}
$restoredMarker = "$Data\settings-restored.txt"
$Restore = $M -and ($ForceSettings -or -not ((Test-Path $restoredMarker) -or (Test-Path 'C:\ProgramData\ControllerSetup\settings-restored.txt')))
function From-Snapshot([string]$Path) { $Path.Replace($M.profileDir, $User.Profile) }

Say "my-console $Version for $($User.Account)$(if ($M) { " (snapshot from $($M.computer), $($M.capturedAt)$(if ($Restore) { ', restoring' }))" })" Cyan
foreach ($f in Get-ChildItem "$Root\steps\*.ps1" | Sort-Object Name) {
    if ($Only -and -not ($Only | Where-Object { $f.BaseName -like "*$_*" })) { continue }
    . $f.FullName
}
if ($Restore -and -not $Only) { Set-Content $restoredMarker "Restored from $($M.computer) snapshot $($M.capturedAt)" }
Set-Content "$Data\installed-version.txt" $Version

$failed = @($Run.Results | Where-Object Status -eq 'FAILED')
Say ''
foreach ($n in $Run.Notes) { Say "* $n" Yellow }
if ($failed) { Say "$($failed.Count) step(s) failed - fix what they say and run setup again (it picks up where it left off)." Red }
else { Say 'Done.' Green }
if ($Run.Reboot) {
    Say 'A driver asked for a restart.' Yellow
    if (-not $Unattended -and (Read-Host 'Restart now? [y/N]') -match '^y') { Restart-Computer -Force }
}
Stop-Transcript | Out-Null
if ($failed) { exit 1 }

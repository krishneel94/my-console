# Installs the NuvioDeck release defaults.psd1 pins and runs files\nuviodeck\patch.ps1 on it. patch.ps1 skips a part
# whose code NuvioDeck changed and still succeeds, so a "skipped" or "partly" line fails here.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$root\lib\common.ps1"
$Cfg = Import-PowerShellDataFile "$root\defaults.psd1"
New-Item -ItemType Directory $Cache -Force | Out-Null
$a = Get-GitHubAsset $Cfg.nuviodeck_repo '(?i)windows.*\.msi$'
Install-Exe 'msiexec.exe' "/i `"$(Get-Download $a.Url $a.Name $a.Sha256)`" /qn /norestart"
"NuvioDeck $($a.Version) installed"

$dir = "$env:TEMP\NuvioDeckPatch"
Copy-Item "$root\files\nuviodeck" $dir -Recurse -Force
Build-CSharp "$dir\keyboard.cs" "$dir\keyboard.exe"
$o = & powershell -NoProfile -ExecutionPolicy Bypass -File "$dir\patch.ps1" | Out-String
$o
if ($LASTEXITCODE -or $o -notmatch 'patched \(original kept' -or $o -match 'skipped|partly') { throw "patch.ps1 does not fully apply to NuvioDeck $($a.Version)" }

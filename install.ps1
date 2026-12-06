# One-line install, in an admin PowerShell:
#   irm https://raw.githubusercontent.com/krishneel94/my-console/main/install.ps1 | iex
# Downloads the latest release (or main, before the first release) and runs its setup.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$repo = 'krishneel94/my-console'
$url = "https://raw.githubusercontent.com/$repo/main/install.ps1"
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')) {
    Start-Process powershell -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -NoExit -Command `"irm $url | iex`""
    return
}
$dir = 'C:\ProgramData\my-console\cache'
New-Item -ItemType Directory $dir -Force | Out-Null
$r = try { (Invoke-RestMethod "https://api.github.com/repos/$repo/releases?per_page=1" -Headers @{ 'User-Agent' = 'my-console' })[0] } catch { $null }   # newest, pre-releases included
$a = if ($r) { $r.assets | Where-Object name -like 'my-console-*.zip' | Select-Object -First 1 }
if ($a) { $zipUrl = $a.browser_download_url; Write-Host "my-console $($r.tag_name)" -ForegroundColor Cyan }
else { $zipUrl = "https://github.com/$repo/archive/refs/heads/main.zip"; Write-Host 'my-console (main branch, no release yet)' -ForegroundColor Cyan }
$zip = "$dir\install.zip"
Invoke-WebRequest $zipUrl -OutFile $zip -UseBasicParsing
if ($a -and $a.digest -and "sha256:$((Get-FileHash $zip -Algorithm SHA256).Hash.ToLower())" -ne $a.digest) { throw 'download checksum mismatch' }
Remove-Item "$dir\install" -Recurse -Force -ErrorAction SilentlyContinue
Expand-Archive $zip "$dir\install" -Force
$setup = Get-ChildItem "$dir\install" -Recurse -Filter setup.ps1 | Select-Object -First 1
& powershell -NoProfile -ExecutionPolicy Bypass -File $setup.FullName

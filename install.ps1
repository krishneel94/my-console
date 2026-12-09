# One-line install, in an admin PowerShell:
#   irm https://raw.githubusercontent.com/krishneel94/my-console/main/install.ps1 | iex
# Downloads the newest release, checks its signature and runs its setup.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$repo = 'krishneel94/my-console'
$key = 'ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIKiyqe7k7WddRnYEycaPNECbR87U3djiX6qjPXwUL510'   # same as release_key in defaults.psd1
$url = "https://raw.githubusercontent.com/$repo/main/install.ps1"
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')) {
    Start-Process powershell -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -NoExit -Command `"irm $url | iex`""
    return
}
$dir = 'C:\ProgramData\my-console\cache'
New-Item -ItemType Directory $dir -Force | Out-Null
$r = (Invoke-RestMethod "https://api.github.com/repos/$repo/releases?per_page=1" -Headers @{ 'User-Agent' = 'my-console' })[0]   # newest, pre-releases included
$a = $r.assets | Where-Object name -like 'my-console-*.zip' | Select-Object -First 1
$s = $r.assets | Where-Object name -eq "$($a.name).sig"
if (-not ($a -and $s)) { throw "release $($r.tag_name) has no signed zip" }
Write-Host "my-console $($r.tag_name)" -ForegroundColor Cyan
$zip = "$dir\install.zip"
Invoke-WebRequest $a.browser_download_url -OutFile $zip -UseBasicParsing
Invoke-WebRequest $s.browser_download_url -OutFile "$zip.sig" -UseBasicParsing
Set-Content "$dir\signers" "my-console $key" -Encoding Ascii
Set-Content "$dir\sha" (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower() -NoNewline -Encoding Ascii
cmd /c "`"$env:WINDIR\System32\OpenSSH\ssh-keygen.exe`" -Y verify -f `"$dir\signers`" -I my-console -n my-console -s `"$zip.sig`" < `"$dir\sha`"" | Out-Null
if ($LASTEXITCODE) { throw 'the release zip is not signed with the my-console key' }
Remove-Item "$dir\install" -Recurse -Force -ErrorAction SilentlyContinue
Expand-Archive $zip "$dir\install" -Force
$setup = Get-ChildItem "$dir\install" -Recurse -Filter setup.ps1 | Select-Object -First 1
& powershell -NoProfile -ExecutionPolicy Bypass -File $setup.FullName

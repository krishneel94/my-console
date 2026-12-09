# Runs as SYSTEM from the "my-console Update" task: downloads the newest release and runs its setup.
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$data = 'C:\ProgramData\my-console'
$log = "$data\logs\update.log"
Set-Content $log "my-console update $(Get-Date -Format 'yyyy-MM-dd HH:mm')"
try {
    $cfg = Import-PowerShellDataFile "$data\app\defaults.psd1"
    $saved = Get-Content "$data\settings.json" -Raw -ErrorAction SilentlyContinue | ConvertFrom-Json
    $repo, $key = $(if ($saved -and $saved.repo) { $saved.repo, $saved.release_key } else { $cfg.repo, $cfg.release_key })
    # the newest release, pre-releases included (GitHub's "latest" skips them)
    $r = (Invoke-RestMethod "https://api.github.com/repos/$repo/releases?per_page=1" -Headers @{ 'User-Agent' = 'my-console' })[0]
    $have = (Get-Content "$data\installed-version.txt" -ErrorAction SilentlyContinue) -join ''
    $new = $r.tag_name.TrimStart('v')
    if ($have -and [version]($new -replace '-.*') -le [version]($have -replace '-.*')) { Add-Content $log "Up to date ($have)."; exit 0 }
    $a = $r.assets | Where-Object name -like 'my-console-*.zip' | Select-Object -First 1
    $s = $r.assets | Where-Object name -eq "$($a.name).sig"
    if (-not ($a -and $s -and $key)) { throw "release $new has no signed zip, or there is no release key" }
    Add-Content $log "Downloading $new (installed: $(if ($have) { $have } else { 'unknown' }))..."
    $zip = "$data\cache\$($a.name)"; New-Item -ItemType Directory (Split-Path $zip) -Force | Out-Null
    Invoke-WebRequest $a.browser_download_url -OutFile $zip -UseBasicParsing
    Invoke-WebRequest $s.browser_download_url -OutFile "$zip.sig" -UseBasicParsing
    Set-Content "$data\cache\signers" "my-console $key" -Encoding Ascii
    Set-Content "$data\cache\sha" (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower() -NoNewline -Encoding Ascii
    cmd /c "`"$env:WINDIR\System32\OpenSSH\ssh-keygen.exe`" -Y verify -f `"$data\cache\signers`" -I my-console -n my-console -s `"$zip.sig`" < `"$data\cache\sha`"" | Out-Null
    if ($LASTEXITCODE) { throw "the $new zip is not signed with the release key" }
    $dir = "$data\cache\release"; Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
    Expand-Archive $zip $dir -Force
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$dir\setup.ps1" -Unattended *>> $log
    Add-Content $log $(if ($LASTEXITCODE) { 'Some steps failed (see above).' } else { "Updated to $new." })
} catch { Add-Content $log "Update failed: $($_.Exception.Message)" }

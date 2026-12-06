# Runs as SYSTEM from the "my-console Update" task: downloads the newest release and runs its setup.
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$data = 'C:\ProgramData\my-console'
$log = "$data\logs\update.log"
Set-Content $log "my-console update $(Get-Date -Format 'yyyy-MM-dd HH:mm')"
try {
    $repo = (Import-PowerShellDataFile "$data\app\defaults.psd1").repo
    $saved = Get-Content "$data\settings.json" -Raw -ErrorAction SilentlyContinue | ConvertFrom-Json
    if ($saved -and $saved.repo) { $repo = $saved.repo }
    # the newest release, pre-releases included (GitHub's "latest" skips them)
    $r = (Invoke-RestMethod "https://api.github.com/repos/$repo/releases?per_page=1" -Headers @{ 'User-Agent' = 'my-console' })[0]
    $have = (Get-Content "$data\installed-version.txt" -ErrorAction SilentlyContinue) -join ''
    $new = $r.tag_name.TrimStart('v')
    if ($have -and [version]$new -le [version]$have) { Add-Content $log "Up to date ($have)."; exit 0 }
    $a = $r.assets | Where-Object name -like 'my-console-*.zip' | Select-Object -First 1
    Add-Content $log "Downloading $new (installed: $(if ($have) { $have } else { 'unknown' }))..."
    $zip = "$data\cache\$($a.name)"; New-Item -ItemType Directory (Split-Path $zip) -Force | Out-Null
    Invoke-WebRequest $a.browser_download_url -OutFile $zip -UseBasicParsing
    if ($a.digest -and "sha256:$((Get-FileHash $zip -Algorithm SHA256).Hash.ToLower())" -ne $a.digest) { throw 'download checksum mismatch' }
    $dir = "$data\cache\release"; Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
    Expand-Archive $zip $dir -Force
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$dir\setup.ps1" -Unattended *>> $log
    Add-Content $log $(if ($LASTEXITCODE) { 'Some steps failed (see above).' } else { "Updated to $new." })
} catch { Add-Content $log "Update failed: $($_.Exception.Message)" }

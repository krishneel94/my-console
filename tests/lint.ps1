# Every PowerShell file parses in Windows PowerShell 5.1, pins are (tag, sha256), and JSON / XML files load.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$bad = @()

Get-ChildItem $root -Recurse -File -Include *.ps1, *.psm1, *.psd1 | ForEach-Object {
    $errors = $null
    [void][Management.Automation.Language.Parser]::ParseFile($_.FullName, [ref]$null, [ref]$errors)
    $bad += $errors | ForEach-Object { "$($_.Extent.File):$($_.Extent.StartLineNumber) $($_.Message)" }
}
foreach ($p in (Import-PowerShellDataFile "$root\defaults.psd1").pinned.GetEnumerator()) {
    if ($p.Value.Count -ne 2 -or $p.Value[1] -notmatch '^[0-9a-f]{64}$') { $bad += "pinned $($p.Key): want tag, sha256" }
}
Get-ChildItem "$root\files" -Recurse -File -Include *.json, *.xml | ForEach-Object {
    $text = Get-Content $_.FullName -Raw
    try { if ($_.Extension -eq '.json') { $text | ConvertFrom-Json | Out-Null } else { [void][xml]$text } } catch { $bad += "$($_.FullName): $_" }
}
$key = (Import-PowerShellDataFile "$root\defaults.psd1").release_key
if ((Get-Content "$root\install.ps1" -Raw) -notmatch [regex]::Escape("'$key'")) { $bad += 'install.ps1: release key differs from defaults.psd1' }
if ($bad) { $bad; throw "$($bad.Count) problem(s)" }

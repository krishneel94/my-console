# Every JoyXoff profile survives text -> .joyx -> text -> .joyx, so setup's import and tools\joyxoff-export.ps1 agree.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$root\lib\joyxoff.ps1"
$bad = 0
foreach ($f in Get-ChildItem "$root\files\joyxoff\*" -Include *.txt, *.profile) {
    $lines = @(Get-Content $f.FullName)
    $target = "$($lines -match '^target ' | Select-Object -First 1)" -replace '^target '
    if (-not $target) { $target = 'process' }
    $a = ConvertTo-Joyx $lines
    $b = ConvertTo-Joyx @(ConvertFrom-Joyx $a $target)
    if ([Convert]::ToBase64String($a) -ne [Convert]::ToBase64String($b)) { "FAIL $($f.Name)"; $bad++ } else { "ok   $($f.Name)" }
}
if ($bad) { throw "$bad profile(s) do not round-trip" }

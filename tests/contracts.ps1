# What one tool relies on from another: keys, window titles, paths, command lines, and the repo files setup copies.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$bad = @()
function Want($ok, $what) { if ($ok) { "ok   $what" } else { "FAIL $what"; $script:bad += $what } }
function Grab($path, $pattern) { $m = Select-String -Path "$root\$path" -Pattern $pattern | Select-Object -First 1; if ($m) { $m.Matches[0].Groups[1].Value } }
$steps = Get-Content "$root\steps\*.ps1" -Raw
$pad = 'files\apps\ConsolePad.cs'

$ds4 = ([xml](Get-Content "$root\files\ds4windows\Profiles\Default.xml" -Raw)).DS4Windows
$ps = [Convert]::ToInt32((Grab $pad 'ReadInt32\(l\) == 0x([0-9A-Fa-f]+) && .*psHeld'), 16)
$f4 = [Convert]::ToInt32((Grab $pad '== 0x([0-9A-Fa-f]+)\)\s*// WM_SYSKEYDOWN F4'), 16)
Want ([int]$ds4.Control.Key.PS -eq $ps) "DS4Windows PS key is the one ConsolePad's app switcher hooks ($ps)"
Want ($ds4.Control.Macro.Mute -eq "18/$f4") 'DS4Windows Mute is the Alt+F4 ConsolePad watches for'
Want ($ds4.DualSenseControllerSettings.AudioSettings.EnableMicrophonePassthrough -eq 'true') 'DS4Windows passes the DualSense mic through (voice typing)'

$title = Grab $pad 'Text = "([^"]+)";'
$jx = Get-Content "$root\files\joyxoff\console-keyboard.txt"
Want ($jx -contains "name $title") "JoyXoff keyboard profile is named after ConsolePad's window ($title)"
$exe = ($jx -match '^path ') -replace '^path '
Want ($steps -match [regex]::Escape("Build-CSharp `"`$Root\files\apps\ConsolePad.cs`" '$exe'")) "JoyXoff keyboard profile's path is where setup builds ConsolePad"
Want ((Grab 'files\apps\nuviodeck-gate\gate_common.h' 'lstrcmpW\(t, L"([^"]+)"\)') -eq $title) "NuvioDeck gate looks for ConsolePad's window ($title)"

$padText = Get-Content "$root\$pad" -Raw
Want ($steps -match 'sherpa-onnx-c-api\.dll' -and $padText -match 'sherpa-onnx-c-api\.dll') 'setup copies the sherpa-onnx DLL ConsolePad loads'
Want ($steps -match "'--voice'" -and $padText -match '"--voice"') 'setup passes --voice, which ConsolePad reads'
Want ((Import-PowerShellDataFile "$root\defaults.psd1").sherpa_url -match '/v2\.0\.4/' -and $padText -match "sherpa-onnx 2\.0\.4") "ConsolePad's sherpa-onnx structs match the pinned version"

# Every repo file setup uses exists (files\build is made by tools\release.sh); foreach loops over literal names are expanded.
foreach ($file in @(Get-ChildItem "$root\steps\*.ps1") + (Get-Item "$root\setup.ps1", "$root\update.ps1")) {
    $ast = [Management.Automation.Language.Parser]::ParseFile($file.FullName, [ref]$null, [ref]$null)
    foreach ($s in $ast.FindAll({ param($n) $n -is [Management.Automation.Language.ExpandableStringExpressionAst] -and $n.Value -like '$Root\*' -and $n.Value -notlike '$Root\files\build\*' }, $true)) {
        $paths = @($s.Value)
        foreach ($v in $s.NestedExpressions.VariablePath.UserPath | Where-Object { $_ -ne 'Root' }) {
            $loop = $s; while ($loop -and -not ($loop -is [Management.Automation.Language.ForEachStatementAst] -and $loop.Variable.VariablePath.UserPath -eq $v)) { $loop = $loop.Parent }
            $names = if ($loop) { $loop.Condition.FindAll({ param($n) $n -is [Management.Automation.Language.StringConstantExpressionAst] }, $true).Value }
            $paths = foreach ($p in $paths) { foreach ($n in $names) { $p.Replace("`$$v", $n) } }
        }
        if (-not $paths) { Want $false "$($file.Name): can't resolve $($s.Value)" }
        foreach ($p in $paths) { Want (Test-Path ($p -replace '^\$Root', $root)) "$($file.Name) uses $p" }
    }
}

if ($bad) { throw "$($bad.Count) contract(s) broken" }

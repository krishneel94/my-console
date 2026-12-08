# Compiles every C# helper with setup's own Build-CSharp, called exactly as the steps call it.
param([string]$Dir = "$env:TEMP\my-console-apps")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$root\lib\common.ps1"
$build = ${function:Build-CSharp}
$built = @()
function Build-CSharp($Src, $Out, $Refs = @(), $Target = 'winexe', $Extra = @()) {
    & $build $Src (Join-Path $Dir ([IO.Path]::ChangeExtension((Split-Path $Src -Leaf), 'exe'))) $Refs $Target $Extra
    $script:built += (Resolve-Path $Src).Path
    "ok   $(Split-Path $Src -Leaf)"
}
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
foreach ($file in Get-ChildItem "$root\steps\*.ps1") {
    $ast = [Management.Automation.Language.Parser]::ParseFile($file.FullName, [ref]$null, [ref]$null)
    $ast.EndBlock.Statements | Where-Object { $_ -is [Management.Automation.Language.AssignmentStatementAst] } | ForEach-Object { . ([scriptblock]::Create($_.Extent.Text)) }
    $patchDir = "$root\files\nuviodeck"   # setup builds keyboard.cs from its installed copy
    $ast.FindAll({ param($n) $n -is [Management.Automation.Language.CommandAst] -and $n.GetCommandName() -eq 'Build-CSharp' }, $true) | ForEach-Object { . ([scriptblock]::Create($_.Extent.Text)) }
}
$missed = Get-ChildItem "$root\files\apps\*.cs", "$root\files\nuviodeck\*.cs" | Where-Object FullName -notin $built
if ($missed) { throw "not built by any step: $($missed.Name -join ', ')" }

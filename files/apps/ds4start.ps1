# Starts DS4Windows and minimizes its window (it ignores -m and would cover Playnite / Xbox mode).
param([string]$Exe)
Add-Type -Name W -Namespace U -MemberDefinition '[DllImport("user32.dll")] public static extern bool ShowWindow(System.IntPtr h, int c);'
$p = Start-Process $Exe -ArgumentList '-m' -WorkingDirectory (Split-Path $Exe) -PassThru
for ($i = 0; $i -lt 120; $i++) {
    Start-Sleep -Milliseconds 500; $p.Refresh()
    if ($p.MainWindowHandle -ne 0) { [U.W]::ShowWindow($p.MainWindowHandle, 6) | Out-Null; break }
}

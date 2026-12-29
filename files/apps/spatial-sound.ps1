# Picks a spatial sound format for the TV output in Settings, as a person would: the stored value alone doesn't start the
# Dolby encoder. Audio Lab runs it after Windows re-created the TV output.   spatial-sound.ps1 "Dolby Atmos for Home Theater"
param([string]$Want = 'Dolby Atmos for Home Theater')
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [Windows.Automation.AutomationElement]; $CT = [Windows.Automation.ControlType]
function Cond($p, $v) { New-Object Windows.Automation.PropertyCondition($p, $v) }
function Win { $A::RootElement.FindFirst('Children', (Cond $A::NameProperty 'Settings')) }
$match = (Get-Content 'C:\ProgramData\AudioLab\output.txt' -ErrorAction SilentlyContinue) -join ''; if (-not $match) { $match = 'SAMSUNG' }
Start-Process 'ms-settings:sound'
$w = $null; for ($i = 0; $i -lt 40 -and -not $w; $i++) { Start-Sleep -Milliseconds 300; $w = Win }
if (-not $w) { return }
try {
    Start-Sleep 2
    $dev = $w.FindAll('Descendants', (Cond $A::ControlTypeProperty $CT::Button)) | Where-Object { $_.Current.Name -match $match } | Select-Object -First 1
    $dev.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep 3
    $combo = (Win).FindAll('Descendants', (Cond $A::ControlTypeProperty $CT::ComboBox)) | Where-Object { $_.Current.Name -match 'Spatial' } | Select-Object -First 1
    $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep 1
    $item = $combo.FindAll('Descendants', (Cond $A::ControlTypeProperty $CT::ListItem)) | Where-Object { $_.Current.Name -eq $Want } | Select-Object -First 1
    if ($item) { $item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep 2 }
} finally { try { (Win).GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close() } catch { } }

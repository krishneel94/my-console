# Waits up to two minutes for the game's window (a program inside one of the |-separated folders) and asks the
# "JoyXoff Game Profiles" task to give that program an empty profile.
param([string]$Dirs)
Add-Type 'using System; using System.Runtime.InteropServices; public static class Fg { [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint p); }'
$roots = $Dirs.Split('|') | ForEach-Object { $_.TrimEnd('\') + '\' }
for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep 2
    $id = 0; [void][Fg]::GetWindowThreadProcessId([Fg]::GetForegroundWindow(), [ref]$id)
    $exe = (Get-Process -Id $id -ErrorAction SilentlyContinue).Path
    if ($exe -and ($roots | Where-Object { $exe.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) })) {
        Set-Content "C:\ProgramData\GameControls\requests\$([Guid]::NewGuid()).txt" $exe
        schtasks /run /tn 'JoyXoff Game Profiles' | Out-Null
        return
    }
}
Add-Content "$env:TEMP\GameControls.log" "$(Get-Date -Format s) no window from $Dirs in front within two minutes"

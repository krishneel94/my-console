# Patches NuvioCodeineXO (a Nuvio Desktop fork) for the controller: in the player, Square opens audio tracks, Triangle
# subtitles, View the sources, and Options or Cross (when no control has focus) plays and pauses, like NuvioDeck;
# PlayStation glyphs in the hint bar, which only shows buttons that do something; Cross on a text box (search, sign-in)
# opens ConsolePad's keyboard, and the pad is ignored while another window is in front. The class patches are built by
# tools/build-nuviodeck-ps.sh codeine-pad|codeine-hintbar|codeine-typing.
# Runs as SYSTEM from the "Nuvio Patch" task (startup, daily, on demand); safe to run again, a patched jar is skipped.
param([switch]$Force)   # -Force (or the 'force' flag file): close the app if it is running
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$log = Join-Path $here 'patch.log'
function Say($m) { $l = "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $m"; Add-Content $log $l; Write-Output $m }
$flag = Join-Path $here 'requests\force'
if (Test-Path $flag) { $Force = $true; Remove-Item $flag }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$xbox = Test-Path (Join-Path $here 'xbox')     # Xbox pads: keep the app's own Xbox icons
$marker = "controller-pc/patched-codeine-v4$(if ($xbox) { '-xbox' })"

# installed per user, in each profile's LocalAppData
$jars = @(Get-ChildItem 'C:\Users\*\AppData\Local\Programs\NuvioCodeineXO\app\composeApp-desktop-*.jar' -ErrorAction SilentlyContinue)
if (-not $jars) { Say 'NuvioCodeineXO is not installed'; exit 0 }
$code = 0
foreach ($jar in $jars) {
    $version = (Select-String -Path (Join-Path $jar.DirectoryName 'NuvioCodeineXO.cfg') -Pattern 'app-version=(.+)' -ErrorAction SilentlyContinue).Matches.Groups[1].Value
    $z = [IO.Compression.ZipFile]::OpenRead($jar.FullName)
    $done = [bool]$z.GetEntry($marker); $older = [bool]($z.Entries | Where-Object FullName -like 'controller-pc/patched-*'); $z.Dispose()
    if ($done) { Say "NuvioCodeineXO $version is already patched"; continue }
    if (Get-Process NuvioCodeineXO -ErrorAction SilentlyContinue) {
        if (-not $Force) { Say "NuvioCodeineXO $version is running; it will be patched next time it is closed"; $code = 2; continue }
        Get-Process NuvioCodeineXO | Stop-Process -Force; Start-Sleep 2
    }
    $backup = Join-Path $here "backup\$($jar.BaseName)-$version.jar"
    if ($older) { if (-not (Test-Path $backup)) { Say "NuvioCodeineXO $version has an older patch and no backup to redo it from"; $code = 1; continue } }
    elseif (-not (Test-Path $backup)) { New-Item -ItemType Directory (Split-Path $backup) -Force | Out-Null; Copy-Item $jar.FullName $backup }
    $tmp = "$($jar.FullName).tmp"; Copy-Item $(if ($older) { $backup } else { $jar.FullName }) $tmp -Force
    $z = [IO.Compression.ZipFile]::Open($tmp, 'Update')
    function ReadEntry($name) { $e = $z.GetEntry($name); if (-not $e) { return $null }; $r = New-Object IO.StreamReader($e.Open()); try { $r.ReadToEnd() } finally { $r.Dispose() } }
    function ReadBytes($name) { $e = $z.GetEntry($name); if (-not $e) { return $null }; $s = $e.Open(); $m = New-Object IO.MemoryStream; try { $s.CopyTo($m); $m.ToArray() } finally { $s.Dispose() } }
    function WriteEntry($name, [byte[]]$bytes) { $old = $z.GetEntry($name); if ($old) { $old.Delete() }; $s = $z.CreateEntry($name).Open(); try { $s.Write($bytes, 0, $bytes.Length) } finally { $s.Dispose() } }
    try {
        # player overlay: Cross (Enter) plays/pauses like Space when no control has focus
        $js = ReadEntry 'player-ui/controls.js'
        $nl = if ($js.Contains("`r`n")) { "`r`n" } else { "`n" }
        $find = '  // Play/pause toggles on key release; holding the key starts the speed boost instead.'
        $add = @(
            '  if (event.code === "Enter" && !event.repeat && !state.skipPromptVisible) {   // controller-pc: Cross plays/pauses'
            '    const focused = document.activeElement;'
            '    if (!focused || focused.tagName === "BODY" || focused === root) {'
            '      event.preventDefault(); noteChromeActivity(); requestPlaybackState("setPlaybackStateQuiet", false); return;'
            '    }'
            '  }') -join $nl
        if ($js.Contains($find)) { WriteEntry 'player-ui/controls.js' ([Text.Encoding]::UTF8.GetBytes($js.Replace($find, $add + $nl + $find))); Say '  player: Cross plays/pauses' }
        else { Say '  player: Cross play/pause skipped (this version changed that code)' }

        # compiled Kotlin class patches, swapped in only if the originals are the ones they were built from
        $sha = [Security.Cryptography.SHA256]::Create()
        $classes = { param($name)
            $stock = Get-Content (Join-Path $here "$name-stock.sha256") | ForEach-Object { $h, $n = $_ -split ' ', 2; [pscustomobject]@{ hash = $h; name = $n } }
            if ($stock | Where-Object { $b = ReadBytes $_.name; -not $b -or (-join ($sha.ComputeHash($b) | ForEach-Object { $_.ToString('x2') })) -ne $_.hash }) { return $false }
            $stock | ForEach-Object { $z.GetEntry($_.name).Delete() }
            $root = Join-Path $here $name
            Get-ChildItem $root -Recurse -File | ForEach-Object { WriteEntry ($_.FullName.Substring($root.Length + 1) -replace '\\', '/') ([IO.File]::ReadAllBytes($_.FullName)) }
            $true
        }
        if (& $classes 'pad') { Say '  player buttons: patched' } else { Say '  player buttons: skipped (the app changed; rebuild with build-nuviodeck-ps.sh codeine-pad)' }
        if (& $classes 'typing') { Say '  keyboard opens for text boxes: patched' } else { Say '  keyboard for text boxes: skipped (the app changed; rebuild with build-nuviodeck-ps.sh codeine-typing)' }
        if ($xbox) { Say '  hint bar: Xbox icons kept' }
        elseif (& $classes 'hintbar') { Say '  hint bar: patched' }
        else { Say '  hint bar: skipped (the app changed; rebuild with build-nuviodeck-ps.sh codeine-hintbar)' }
        WriteEntry $marker ([Text.Encoding]::UTF8.GetBytes("$version $(Get-Date -Format s)"))
    } finally { $z.Dispose() }
    Move-Item $tmp $jar.FullName -Force
    Say "NuvioCodeineXO $version patched (original kept in $backup)"
}
exit $code

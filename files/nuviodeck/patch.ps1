# Patches the installed NuvioDeck: PlayStation button glyphs (hint bar + video player) and a controller fix for the
# player's menus (the audio list dropped D-pad focus on every playback update, and fake mouse input in the top-left corner
# during controller use pulled focus away, so X picked the playing track), and search boxes open my-console's on-screen
# keyboard (keyboard.exe) instead of Windows' touch keyboard, which NuvioDeck leaves the controller to while it's up. "HDR" shows in the window title while HDR video plays,
# so Smart HDR Manager turns Windows HDR on.
# Runs as SYSTEM from the "NuvioDeck Patch" task (startup, daily, on demand); safe to run again, a patched jar is skipped.
param([switch]$Force)   # -Force (or the 'force' flag file): close NuvioDeck if it is running
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$log = Join-Path $here 'patch.log'
function Say($m) { $l = "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $m"; Add-Content $log $l; Write-Output $m }
$flag = Join-Path $here 'requests\force'
if (Test-Path $flag) { $Force = $true; Remove-Item $flag }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$xbox = Test-Path (Join-Path $here 'xbox')     # Xbox pads: keep NuvioDeck's own Xbox icons, only the menu fixes
$marker = "controller-pc/patched-v6$(if ($xbox) { '-xbox' })"

$jar = Get-ChildItem "$env:ProgramFiles\NuvioDeck\app\composeApp-desktop-*.jar" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $jar) { Say 'NuvioDeck is not installed'; exit 0 }
$version = (Select-String -Path "$env:ProgramFiles\NuvioDeck\app\NuvioDeck.cfg" -Pattern 'app-version=(.+)' -ErrorAction SilentlyContinue).Matches.Groups[1].Value

$z = [IO.Compression.ZipFile]::OpenRead($jar.FullName)
$done = [bool]$z.GetEntry($marker); $older = [bool]($z.Entries | Where-Object FullName -like 'controller-pc/patched-*'); $z.Dispose()
if ($done) { Say "NuvioDeck $version is already patched"; exit 0 }

if (Get-Process NuvioDeck -ErrorAction SilentlyContinue) {
    if (-not $Force) { Say "NuvioDeck $version is running; it will be patched next time it is closed"; exit 2 }
    Get-Process NuvioDeck | Stop-Process -Force; Start-Sleep 2
}

$backup = Join-Path $here "backup\$($jar.BaseName)-$version.jar"
if ($older) { if (-not (Test-Path $backup)) { Say "NuvioDeck $version has an older patch and no backup to redo it from"; exit 1 } }
elseif (-not (Test-Path $backup)) { New-Item -ItemType Directory (Split-Path $backup) -Force | Out-Null; Copy-Item $jar.FullName $backup }
$tmp = "$($jar.FullName).tmp"; Copy-Item $(if ($older) { $backup } else { $jar.FullName }) $tmp -Force
$z = [IO.Compression.ZipFile]::Open($tmp, 'Update')
function ReadEntry($name) { $e = $z.GetEntry($name); if (-not $e) { return $null }; $r = New-Object IO.StreamReader($e.Open()); try { $r.ReadToEnd() } finally { $r.Dispose() } }
function ReadBytes($name) { $e = $z.GetEntry($name); if (-not $e) { return $null }; $s = $e.Open(); $m = New-Object IO.MemoryStream; try { $s.CopyTo($m); $m.ToArray() } finally { $s.Dispose() } }
function WriteEntry($name, [byte[]]$bytes) { $old = $z.GetEntry($name); if ($old) { $old.Delete() }; $s = $z.CreateEntry($name).Open(); try { $s.Write($bytes, 0, $bytes.Length) } finally { $s.Dispose() } }
function Swap([ref]$text, $find, $replace, $what) {
    if ($text.Value.Contains($find)) { $text.Value = $text.Value.Replace($find, $replace); return $true }
    Say "  skipped $what (this NuvioDeck version changed that code)"; return $false
}
try {
    # video player overlay (HTML/JS)
    $js = ReadEntry 'player-ui/controls.js'
    $nl = if ($js.Contains("`r`n")) { "`r`n" } else { "`n" }
    $ps = (Get-Content (Join-Path $here 'ps-glyphs.js') -Raw) -replace "`r?`n", $nl
    if ($js.Contains('renderXboxGlyphHtmlStock')) { throw 'player overlay is already modified; restore the original jar from the backup first' }
    $ok = $xbox -or (Swap ([ref]$js) "function renderXboxGlyphHtml(glyph) {" ($ps + $nl + "function renderXboxGlyphHtmlStock(glyph) {") 'player glyphs')
    $ok = (Swap ([ref]$js) '  audioTrackList.textContent = "";' ('  const keepFocus = audioTrackList.contains(document.activeElement) ? document.activeElement.dataset.trackId : null;' + $nl + '  audioTrackList.textContent = "";') 'audio list focus') -and $ok
    $ok = (Swap ([ref]$js) 'row.className = `track-row audio-track-row${track.selected ? " selected" : ""}`;' ('row.className = `track-row audio-track-row${track.selected ? " selected" : ""}`;' + $nl + '    row.dataset.trackId = String(trackIdValue(track));') 'audio row ids') -and $ok
    $ghost = (Get-Content (Join-Path $here 'ghost-click.js') -Raw) -replace "`r?`n", $nl
    $ok = (Swap ([ref]$js) 'send("controlsReady", 0);' ($ghost + 'send("controlsReady", 0);') 'controller ghost click') -and $ok
    $ok = (Swap ([ref]$js) '    audioTrackList.appendChild(row);' ('    audioTrackList.appendChild(row);' + $nl + '    if (keepFocus !== null && row.dataset.trackId === keepFocus) row.focus({ preventScroll: true });') 'audio focus restore') -and $ok
    WriteEntry 'player-ui/controls.js' ([Text.Encoding]::UTF8.GetBytes($js))
    Say "  player overlay: $(if ($ok) { 'patched' } else { 'partly patched' })"

    # compiled Kotlin class patches (files\nuviodeck\<name>, build-nuviodeck-ps.sh): swapped in only if the
    # originals are the ones they were built from
    $sha = [Security.Cryptography.SHA256]::Create()
    $classes = { param($name)
        $stock = Get-Content (Join-Path $here "$name-stock.sha256") | ForEach-Object { $h, $n = $_ -split ' ', 2; [pscustomobject]@{ hash = $h; name = $n } }
        if ($stock | Where-Object { $b = ReadBytes $_.name; -not $b -or (-join ($sha.ComputeHash($b) | ForEach-Object { $_.ToString('x2') })) -ne $_.hash }) { return $false }
        $stock | ForEach-Object { $z.GetEntry($_.name).Delete() }
        $root = Join-Path $here $name
        Get-ChildItem $root -Recurse -File | ForEach-Object { WriteEntry ($_.FullName.Substring($root.Length + 1) -replace '\\', '/') ([IO.File]::ReadAllBytes($_.FullName)) }
        $true
    }
    if ($xbox) { Say '  hint bar: Xbox icons kept' }
    elseif (& $classes 'hintbar') { Say '  hint bar: patched' }
    else { Say '  hint bar: skipped (NuvioDeck changed it; rebuild files/nuviodeck/hintbar with build-nuviodeck-ps.sh)' }
    # "HDR" in the window title while HDR video plays, for Smart HDR Manager
    if (& $classes 'hdrtitle') { Say '  HDR window title: patched' }
    else { Say '  HDR window title: skipped (NuvioDeck changed its player; rebuild with build-nuviodeck-ps.sh hdrtitle)' }
    # NuvioDeck leaves the controller to my-console's on-screen keyboard while it is up, and keeps focus and its cursor
    $keyboardPad = & $classes 'keyboardpad'
    if ($keyboardPad) { Say '  controller while typing: patched' }
    else { Say '  controller while typing: skipped (rebuild with build-nuviodeck-ps.sh keyboardpad)' }

    # search boxes: NuvioDeck starts TabTip.exe by its full path; point that at keyboard.exe (a class-file string: tag 1, u2 length, bytes)
    $cls = 'com/nuvio/app/controller/WindowsVirtualKeyboardManager.class'
    $latin = [Text.Encoding]::GetEncoding(28591)
    $tabtip = 'C:\Program Files\Common Files\microsoft shared\ink\TabTip.exe'; $mine = Join-Path $here 'keyboard.exe'
    $c = $latin.GetString([byte[]](ReadBytes $cls))
    $from = "$([char]1)$([char]0)$([char]$tabtip.Length)$tabtip"
    if ((Test-Path $mine) -and $c.Contains($from)) {
        WriteEntry $cls $latin.GetBytes($c.Replace($from, "$([char]1)$([char]0)$([char]$mine.Length)$mine"))
        Say '  search keyboard: patched'
    } else { Say '  skipped search keyboard (this NuvioDeck version changed that code)' }

    WriteEntry $marker ([Text.Encoding]::UTF8.GetBytes("$version $(Get-Date -Format s)"))
} finally { $z.Dispose() }
Move-Item $tmp $jar.FullName -Force
# tells ConsolePad that this jar leaves the pad to its keyboard (it ignores the flag once the jar is newer)
$flagFile = Join-Path $here 'keyboardpad.on'
if ($keyboardPad) { Set-Content $flagFile $version } else { Remove-Item $flagFile -ErrorAction SilentlyContinue }
Say "NuvioDeck $version patched (original kept in $backup)"

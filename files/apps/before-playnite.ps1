# Selene settings, applied while Playnite isn't running so nothing saves over them: ConsoleIntro.exe runs this at
# every sign-in just before it starts Playnite, and setup runs it when Playnite is closed.
#   - a Solaris setup from an older my-console moves to Selene, once (a theme picked later stays)
#   - the console's rows (Games, Media, Utilities) as Selene's tabs, unless chosen otherwise in Selene
#   - the profile name from console-name.txt next to this script (Selene's on-screen keyboard has no "&")
param([string]$Roaming = $env:APPDATA)
$pn = "$Roaming\Playnite"; $utf8 = New-Object Text.UTF8Encoding $false
# Playnite's "start in safe mode?" question (after it was closed while starting) needs a mouse; start normally
Remove-Item "$pn\safestart.flag" -ErrorAction SilentlyContinue
$selene = 'Selene_a98e0027-fa6a-4f5e-a087-bad8d69f2443'; $fs = "$pn\fullscreenConfig.json"; $stamp = "$pn\my-console-selene"
if ((Test-Path "$pn\Themes\Fullscreen\$selene") -and (Test-Path $fs) -and -not (Test-Path $stamp)) {
    $t = [IO.File]::ReadAllText($fs)
    if ($t -match '"Theme"\s*:\s*"Solaris_') { [IO.File]::WriteAllText($fs, ($t -replace '("Theme"\s*:\s*)"Solaris_[^"]*"', "`$1`"$selene`""), $utf8) }
    [IO.File]::WriteAllText($stamp, '')
}
$dir = "$pn\ExtensionsData\cd424c29-97f4-4dd0-aa66-4d8e01cc8724"   # Selene Core's data
if (-not (Test-Path "$pn\Extensions\SeleneCore_cd424c29-97f4-4dd0-aa66-4d8e01cc8724")) { return }
New-Item -ItemType Directory $dir -Force | Out-Null
# no Selene logo intro: the boot already has its own screens before Playnite (Selene's settings > Start-up turns it back on).
# A new setup also skips the "paste a SteamGridDB key" step (nothing to paste from on a TV; square art is in Look later).
$c = if (Test-Path "$dir\config.json") { Get-Content "$dir\config.json" -Raw | ConvertFrom-Json } else { [pscustomobject]@{ Values = [pscustomobject]@{}; TurnedOff = @('squareart') } }
$quiet = "$pn\my-console-quiet-start"; $save = -not $c.Values.filtertabs
if (-not $c.Values.filtertabs) { $c.Values | Add-Member filtertabs 'playnite' -Force }
if (-not (Test-Path $quiet)) {   # once: switched back on, they stay on
    $c | Add-Member TurnedOff @(@($c.TurnedOff) + 'intro' | Where-Object { $_ } | Select-Object -Unique) -Force
    [IO.File]::WriteAllText($quiet, ''); $save = $true
}
if ($save) { [IO.File]::WriteAllText("$dir\config.json", ($c | ConvertTo-Json -Depth 10), $utf8) }
$name = Get-Content "$PSScriptRoot\console-name.txt" -Encoding UTF8 -ErrorAction SilentlyContinue | Select-Object -First 1
# only the name field is touched: a JSON round trip through PowerShell hangs on the profile's play history
$f = "$dir\profiles.json"
# no profile yet: the language is answered (it follows Playnite's). A new console then goes through Selene's own profile
# steps (name, avatar, theme, background); a reinstall from a private folder (restore-profile, from setup) gets its
# profile made here and skips Selene's first run. All of it stays in Selene's settings.
if (-not (Test-Path $f)) { [IO.File]::WriteAllText("$dir\language-setup-complete", '1') }
if ($name -and (Test-Path "$PSScriptRoot\restore-profile") -and -not (Test-Path $f)) {
    $id = "$([guid]::NewGuid())"
    # "$name": the string from Get-Content carries extra properties that ConvertTo-Json would write out
    $p = [ordered]@{ Id = $id; Name = "$name"; Avatar = 'Avatars/00000-00000.jpg'; Theme = 'selene'; HomeBackground = 'art'
        Created = (Get-Date).ToString('o'); Favorites = @(); Playtime = @{}; LastPlayed = @{} }
    [IO.File]::WriteAllText($f, (@{ Profiles = @($p); ActiveId = $id } | ConvertTo-Json -Depth 5), $utf8)
}
if (Test-Path $f) { Remove-Item "$PSScriptRoot\restore-profile" -ErrorAction SilentlyContinue }   # a profile exists: the marker has done its job
if ($name -and (Test-Path $f)) {
    $t = [IO.File]::ReadAllText($f); $want = '"Name": "' + $name.Replace('\', '\\').Replace('"', '\"') + '"'
    $m = [regex]::Matches($t, '"Name"\s*:\s*"(?:[^"\\]|\\.)*"')
    if ($m.Count -eq 1 -and $m[0].Value -ne $want) { [IO.File]::WriteAllText($f, $t.Remove($m[0].Index, $m[0].Length).Insert($m[0].Index, $want), $utf8) }   # one profile only
}

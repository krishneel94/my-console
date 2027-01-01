# my-console

[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/krishneel94/my-console/badge)](https://scorecard.dev/viewer/?uri=github.com/krishneel94/my-console)

Turn a Windows PC by the TV into a controller-run console.

my-console sets up a PC so it boots straight into Playnite fullscreen and everything runs from a controller: games,
YouTube, films, Spotify, sleep and power. It's for a PC that sits by the TV and does nothing else.

It's tuned for a PS5 DualSense controller. Xbox pads should work, but the button layouts are built around the DualSense.

![Playnite with the Selene theme, Games tab](docs/playnite-games.jpg)

> [!WARNING]
> Setup changes Windows deeply: automatic sign-in, a new shell, startup apps and power settings. Run it on a PC
> dedicated to the TV. It makes a System Restore point before it starts.

```powershell
irm https://raw.githubusercontent.com/krishneel94/my-console/main/install.ps1 | iex
```

It's early and has only run on a few PCs. If something breaks, please [open an issue](https://github.com/krishneel94/my-console/issues).

## Contents

- [Requirements](#requirements)
- [Install](#install)
- [What it changes on your PC](#what-it-changes-on-your-pc)
- [Using it](#using-it)
- [Controls](#controls)
- [Your own settings](#your-own-settings)
- [Update](#update)
- [Undo or uninstall](#undo-or-uninstall)
- [Something not working?](#something-not-working)
- [Limitations](#limitations)
- [Credits](#credits) and [License](#license)

## Requirements

- **Windows 11**, tested on 25H2. Windows' Xbox mode needs build 26200.8457 or newer; check with `winver`.
- **A local account** that will use the TV, and admin rights to run setup.
- **Internet** during setup. Downloads come from each project's official releases.
- **The TV on** while setup runs, so it can find the TV's sound output.
- **A controller.** Setup is tuned for a PS5 DualSense over Bluetooth or USB. Xbox (XInput) pads should work but are
  untested. A Switch Pro pad gets the PlayStation profile, also untested.
- **Wired network** if you want Wake-on-LAN.
- For Dolby Atmos: a soundbar or receiver with Atmos on the TV's eARC port, or connected to the PC.

## Install

1. Sign in on the PC with the account that will use the TV.
2. Right-click the Start button, open **Terminal (Admin)**, and paste the command above. It needs admin rights
   because it installs drivers and changes system settings.
3. Answer four questions: the account, signing in without a password, admin rights, and Windows Update. Setup
   works out the controller type itself. Extras (photo screensaver, boot logo, remote access, a snapshot) are behind
   one more question.
4. At the end, setup offers to pair the controller if none is connected: hold Create and PS until the light flashes.
5. Restart when it asks. If a driver needed the restart, setup finishes by itself afterwards.
6. Do the one-time steps setup prints at the end (switching on Dolby Atmos).

On the first sign-in, **Welcome** opens on the TV once: connecting a controller (if none is), the buttons, and signing
in to YouTube, NuvioDeck, Spotify, Steam and Epic, then your profile in Selene (name, picture, look). ○ twice leaves it. **Utilities > Welcome** opens it again.

<table>
  <tr><td><img src="docs/welcome-start.jpg" alt="Welcome"></td><td><img src="docs/welcome-buttons.jpg" alt="The buttons"></td><td><img src="docs/welcome-signin.jpg" alt="Sign in"></td></tr>
</table>

To read the script first, open [install.ps1](install.ps1). It downloads the latest release and runs `setup.cmd`.

<details>
<summary>Install from a zip instead</summary>

Download `my-console-<version>.zip` from [Releases](https://github.com/krishneel94/my-console/releases), unzip it,
and run `setup.cmd`. It asks for admin rights.

</details>

You can run setup again any time. It skips what's already done. To change your answers, run
`C:\ProgramData\my-console\app\setup.cmd -Configure`. Logs go to `C:\ProgramData\my-console\logs`.

## What it changes on your PC

**Apps it installs**, each pinned to a tested version and checked against its SHA-256 before it runs (the list is
under `pinned` and `playnite_addons` in [defaults.psd1](defaults.psd1)):

- Playnite with the Selene theme (with soft menu sounds), and Extra Metadata Loader
- DS4Windows 5 (with its VIIPER virtual-controller driver) and HidHide, for PlayStation pads. Setup swaps in our build
  of its DS4Windows.dll ([files/ds4windows/quick-detect.patch](files/ds4windows/quick-detect.patch)), which finds a pad as
  soon as it connects instead of 2 s later (`ds4windows_patch`). After the PC sleeps, DS4Windows can lose its link to VIIPER
  (the pad connects but games see nothing), so a task restarts DS4Windows on wake and whenever its log shows that failure
- JoyXoff, which turns the pad into a mouse and keyboard in apps
- NuvioDeck (films and shows), VacuumTube (YouTube's TV interface) and Spotify
- Equalizer APO and Dolby Access, for the sound
- Optional: RustDesk, HackBGRT (boot logo), ViVeTool (Xbox mode), Windows Update Blocker

Apps already on the PC are left as they are.

**Sign-in and startup**

- The console account signs in by itself with no password, at boot and after sleep. Setup asks first. A blank
  password only works at the PC, never over the network.
- Setup asks before making the account an administrator, so admin prompts can be approved from the couch.
- Playnite fullscreen replaces Explorer as that account's shell. Explorer still starts behind it, so Settings, Store
  apps and notifications work. Other accounts keep the normal desktop.
- The taskbar is hidden, the desktop is black, and Steam, OneDrive, Discord and other launchers no longer start at
  sign-in. Turn them back on in Task Manager > Startup apps.

**Power**

- The PC sleeps after 30 minutes without use and wakes with Wake-on-LAN. A film playing or a download keeps it awake,
  and the 30 minutes count from when that ends.
- With `"tv_mac"` set to the TV's MAC address, the PC turns the TV on whenever it starts or wakes (not when a timer
  wakes it for updates). The TV needs its network power-on setting: Samsung "Power On with Mobile", LG "Turn on via
  Wi-Fi", Sony "Remote start". The MAC is in the TV's network status screen or your router's device list.

**Files and tasks**

- Everything lives in `C:\ProgramData\my-console` (your answers in `settings.json`) and in tool folders under
  `C:\ProgramData`, such as `AudioLab` and `ConsolePad`.
- Small helpers start at sign-in as scheduled tasks: the on-screen keyboard, the soundbar keep-alive, the sound
  watcher, sleep and updates. A daily SYSTEM task reads the drives' health (Drive Health).
- The NuvioDeck patch keeps a copy of the original NuvioDeck file in `C:\ProgramData\NuvioDeckPatch\backup`.

## Using it

Playnite opens on Selene's profile screen, then a tab per row: Games, Media and Utilities. Create opens the whole
library as a grid.

**Games** fills itself: installed Steam, Epic and GOG games come in when Playnite starts, and Selene adds any folder
with a program in it from `Games` at the root of each drive (switch that off in Selene's settings > Advanced). Xbox
and Game Pass games need a sign-in once, in Playnite's desktop mode.

<table>
  <tr><td><img src="docs/playnite-profiles.jpg" alt="Selene's profile picker"></td><td><img src="docs/playnite-collection.jpg" alt="The library grid"></td></tr>
</table>

**Media** has YouTube, NuvioDeck, a Browser ([Firefox ESR](https://www.firefox.com/browsers/enterprise/), the long-support Firefox, with the [uBlock Origin](https://github.com/gorhill/uBlock) ad blocker; `"ublock": false` leaves it out, `"firefox": false` skips the Browser tile), Spotify, Kodi if you have it, and any tiles you add.

In the Browser, a click on a link to a video file (`.mkv`, `.mp4`, `.webm`, a Pixeldrain file or list) plays it full
screen in [mpv](https://mpv.io) instead, which also plays files browsers can't, like `.mkv`. Videos inside web
pages (YouTube, streaming sites) stay in the browser, and a link that needs a sign-in or doesn't answer as a video
opens in the browser as before. Ctrl-click or right-click > Save link still downloads.

In mpv, ✕ pauses, ○ closes it and remembers where you were, □ switches subtitles, Create the audio track, and the
D-pad seeks. A list of videos (a Pixeldrain list, or a link to a whole season or arc) starts at the first one you
haven't finished; L1/R1 skip between them and △ shows the list. The link still counts as visited, so sites that mark
watched episodes keep doing so. Pixeldrain's free tier allows about 6 GB a day, in mpv or the browser.
`"video_links": false` turns this off.

**Utilities** has the tools:

- **Audio Lab**: a test sound per speaker, a live map of what each app is sending, upmix presets and an equalizer.
  Its room check measures the sound at your seat with any mic, such as a USB mic or a headset, and
  saves the results as a .csv. It also tries a few centre delays: some soundbars' centre runs ahead of left and right,
  which cancels the upmix around 250 Hz, and it keeps the setting that fixes that.
- **Display**: HDR on or off, SDR brightness in HDR, refresh rate and resolution. A mode change reverts after 15
  seconds unless you keep it.
- **Bluetooth**: pair, connect and forget headphones, speakers and pads.
- **Power**: sleep, restart, shut down, turn the pads off, restart into the BIOS, and the sleep timer.
- **Add game**: lists games that Playnite doesn't have yet: in game folders on any drive (Games, SteamLibrary, XboxGames,
  Epic Games, GOG Games), in Program Files (folders that look like a game: Unity, Unreal or Steam's API), and in Downloads
  and on the Desktop. **Browse…** at the top walks the drives and folders to pick any program yourself. It adds the one you
  pick to Games, with art from Steam when the name matches. It shows when you close the list.
- **Drives**: each drive's health, life left, temperature, bad sectors and free space, from a check that runs at
  startup and every day (`C:\ProgramData\Drives\history.csv` keeps every reading). When a drive starts failing,
  wears out or fills up, a card says so the next time you're back in Playnite, once a day, never over a video.
- **Console status**: a green, amber or red light for each part of the console that's installed: DS4Windows, the
  pad and its mic, ConsolePad and its voice listener, JoyXoff, Playnite, the sound watcher and Equalizer APO, Sunshine, Tailscale, the
  scheduled jobs and the drives. When something is off, the line under it says what and what to try.
- **Files**: browse every drive with the controller and open what you find; videos play in mpv, △ shows a file in
  Explorer. It only reads: nothing is deleted, renamed or moved.
- **Task Manager** and **PowerShell**, a command prompt.
- **NuvioDeck Patch**, **Update my-console** and **Welcome**.

![The Utilities tab](docs/playnite-utilities.jpg)

<table>
  <tr><td><img src="docs/tool-audiolab.jpg" alt="Audio Lab"></td><td><img src="docs/tool-display.jpg" alt="Display"></td></tr>
  <tr><td><img src="docs/tool-bluetooth.jpg" alt="Bluetooth"></td><td><img src="docs/tool-power.jpg" alt="Power"></td></tr>
  <tr><td><img src="docs/tool-drives.jpg" alt="Drives"></td><td></td></tr>
</table>

### Sound

All of the PC's sound goes out as Dolby Atmos through Windows' "Dolby Atmos for Home Theater", which eARC carries
to the soundbar. Equalizer APO spreads stereo to the centre, surrounds and sub, so YouTube and Spotify fill the room.
It stays out of anything that already has its own surround mix. Some driver updates, reboots and HDMI changes make
Windows re-create the TV's output, which comes back as stereo with no Atmos and no Equalizer APO. The sound watcher
puts back its spatial sound, speaker layout, format, enhancements setting and default role, and setup, a startup task
and the watcher attach Equalizer APO again (Equalizer APO attach). The Dolby encoder only starts once Atmos is picked
in Settings > System > Sound > the TV > Spatial sound; with `"spatial_auto": true` the watcher makes that pick itself
(Settings shows for a few seconds).

Every minute the sound watcher also checks the TV's sound card the way Device Manager sees it. If its driver is stuck
until Windows restarts (the TV goes silent though Windows shows sound going out), a card asks in Playnite, never over
a video: ✕ restarts the PC, any other button asks again in an hour. The Console status tile shows it too. Nothing
restarts the sound card itself: that's what leaves it stuck.

Out of the box the sound favours dialogue. For neutral sound, pick Balanced and Flat in Audio Lab. To send films'
own Dolby or DTS tracks to the soundbar untouched (Kodi and NuvioDeck), set `"passthrough": true`.

If the soundbar goes to standby while the TV is on, turn off its auto power-off (often Eco or Auto Power in its menu).
If it has no such setting, `"keep_soundbar_awake": true` plays a sound too quiet to hear to keep it on.

Without an Atmos device, or with plain ARC, setup only makes the TV the default output.

### NuvioDeck patch

NuvioDeck's player menus lost the controller whenever a mouse tool sent input to them, so ✕ or □ closed the audio
and subtitle menus without picking anything. The patch fixes that, keeps the highlighted row in the audio list,
shows PlayStation button icons with a PlayStation pad, and puts "HDR" in the window title during HDR video, so HDR
tools can switch HDR on. It re-applies itself after NuvioDeck updates.

### Optional extras

Each of these is asked during setup or set in `settings.json`:

- A boot intro and your own boot logo (`intro`, `boot_logo`).
- A screensaver that streams a shared Google Photos album (`album_link`). L1+R1 hides a photo for good.
- A slideshow of any shared Google Photos album as a Media tile, to leave on with music: it keeps the screen on, ← →
  change photo, □ plays or pauses whatever is playing (Spotify, say), L1/R1 skip tracks and ○ closes it. Add it to
  `media.json`: `{"name": "Slideshow", "path": "C:\\ProgramData\\AlbumScreensaver\\Slideshow.exe", "args": "/show \"<album link>\"", "pad": true}`
  (an optional number after the link sets the seconds per photo). Videos in the album play muted, up to 3 minutes each, so the music keeps going.
- Windows Update off (`block_windows_updates`).
- No "Windows protected your PC" screen before unsigned downloads run (`"smartscreen": false`). Defender still scans them.
- RustDesk for remote access, or SSH for a separate key-only admin account (`rustdesk`, `ssh_key`).
- Game streaming to a laptop, phone or handheld with [Moonlight](https://moonlight-stream.org), through
  [Sunshine](https://github.com/LizardByte/Sunshine) (`game_streaming`). See [Playing away from the TV](#playing-away-from-the-tv).
- Live sports in Nuvio (`live_sports`): runs the [Nuvio Live Sports](https://github.com/rajhodedara/live-sport-plugin)
  addon on the PC. Setup prints its address; add it in Nuvio under Settings > Addons. With Tailscale it also works on
  your phone or another TV in your tailnet, while the PC is awake. It's a scraper of third-party streaming sites, so
  what plays and how well changes day to day.
- A private AI chat (`local_llm`): runs [llama.cpp](https://github.com/ggml-org/llama.cpp) on the graphics card with
  [Huihui-Qwopus3.5-9B-v3-abliterated](https://huggingface.co/mradermacher/Huihui-Qwopus3.5-9B-v3-abliterated-i1-GGUF)
  (about 6 GB, needs a card with 8 GB). Open `http://<PC's address>:8080/upstream/local/` on a laptop or phone on
  your network, or the PC's Tailscale address from anywhere in your tailnet. Nothing leaves the PC. The model loads on
  the first message (about 20 s) and unloads after 10 idle minutes. It also stops while a video or a game from Playnite
  runs, so they always get the graphics card, and comes back when they close (the programs it makes way for are
  `local_llm_yield_to`). It's an
  *abliterated* model: its refusals were removed, so it answers things other assistants won't. Apps that speak the
  OpenAI API can use `http://<PC's address>:8080/v1`. To use another model, set `local_llm_model_url` and
  `local_llm_model_sha256`. To turn it off, set `local_llm` to `false` and stop the "Local AI" task, or run
  `tools\undo.ps1`.
- A fuller chat page with file access (`local_llm_webui`, with `local_llm` on): [Open WebUI](https://github.com/open-webui/open-webui)
  on port 3000, for the same model, with its chat history, memory and a Knowledge library. Open `http://<PC's address>:3000`;
  **the first person to open it creates the admin account**, so do that straight after setup. Later sign-ups wait for the
  admin to approve them (or turn sign-ups off in Admin Panel > Settings). It runs on the processor in its own Python
  (set up with [uv](https://github.com/astral-sh/uv), every package pinned by hash), never the graphics card.

  It gives the model two tools, in the chat's tools menu (the + by the message box):
  - **Files** (on by default): list folders, read text files (6,000 characters at a time, or the end of a log) and
    search by name.
  - **Files (write)** (off until you turn it on in that chat): create, replace and append to text files, make folders,
    move and rename. It never deletes, and it won't overwrite a file unless you agree.

  Both only work inside the folders in `local_llm_fs_roots` (by default `C:\ProgramData\my-console`; entries can use
  `%USERPROFILE%`, and `*:\Games` means that folder on every drive). Whatever the list says, they refuse `AppData`
  (browser and app sign-ins), `.ssh`, `.git`, setup's private folders and any file whose name looks like a secret
  (`*token*`, `*password*`, `*.key`, `media.json` and the like), and hide sign-in values in `.json` files, which they
  then won't rewrite. The tools run as the console user without admin rights, so setup's own folders are read-only to
  them. `C:\ProgramData\LocalLLM\primer.md` (or `assets\llm\primer.md` in your private folder) becomes every chat's
  starting instructions on the first start; change it later in Admin Panel > Settings > Models. To turn the page off,
  set `local_llm_webui` to `false` and run setup.

### Playing away from the TV

With `game_streaming` on, setup installs Sunshine, which streams the PC's screen to Moonlight on another device. Your
controller plugged into that device works as a pad on the PC.

1. Setup asks for a username and password for Sunshine's web page (or pick them later at `https://localhost:47990`).
2. Install Moonlight on the laptop or phone. At home it finds the PC by itself. Pick it, then on the same device open
   `https://<the PC's name or IP>:47990` (the browser warns about the certificate; that's expected), sign in, and type
   the PIN Moonlight shows on the PIN page.
3. In Moonlight, **Desktop** streams whatever the TV shows, Playnite included.

Away from home, `tailscale` adds [Tailscale](https://tailscale.com), a private link between your own devices with
nothing opened on the router. Setup prints a sign-in link for the PC: open it on any device. Sign in to the Tailscale
app on the laptop with the same account, then add the PC in Moonlight by its Tailscale name. If `tailscale ping <pc>` says "via DERP", the link is
relayed and slower; turning on UPnP on the home router usually fixes that.

Sunshine streams the TV's screen, so the PC must stay plugged into the TV; a TV in standby is fine. The PC has to be
awake. Wake-on-LAN only works from your home network, so for trips set `"sleep": false`, or wake it
from something at home that's always on. Your home upload speed sets the quality: about 20 Mbps is good for 1080p60.

## Controls

Buttons are named the PlayStation way. On an Xbox pad, ✕ is A, ○ is B, □ is X, △ is Y, Options is Menu, Create is View, L1/R1 are LB/RB and L2/R2 are LT/RT.

| Where | Controls |
|---|---|
| Playnite | □ starts a tile, ✕ opens its details, △ searches, ○ goes back. |
| Any app | JoyXoff: left stick moves the pointer, ✕ clicks, □ right-clicks, the right stick scrolls, ○ goes back. |
| Any app | L3+Options opens the on-screen keyboard (except in Kodi, which has its own); in the browser Options alone does. It opens at the top when the text box is low on the screen. It types straight into the app's text box, so you can fix what's already there: ✕ types, □ is Backspace, △ adds a space, L1/R1 move the cursor, L2 is Shift (twice for Caps Lock), R2 switches to symbols, Options presses Enter and closes it, ○ closes it. The bottom row also has Tab and Paste. R3 (or the voice key) closes it and starts voice typing: a "Listening" card shows, you talk, then press R3 again and your words are typed into the box. It runs offline with NVIDIA's [Parakeet](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v2) model (about 650 MB, through [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)) on the pad's mic, which is only on while you talk. L3+□ opens JoyXoff's keyboard, which also works on the sign-in screen. |
| NuvioDeck | △ searches. In the player, □ opens audio tracks and △ opens subtitles. |
| NuvioCodeineXO | If you install it (setup patches it like NuvioDeck, `codeine_patch`): in the player, □ opens audio tracks, △ subtitles, ✕ or Options plays and pauses, L1/R1 skip 10 s; the D-pad, ✕ and ○ work the menus. ✕ on a text box (search, sign-in) opens the on-screen keyboard; ○ or Options closes it. |
| YouTube | VacuumTube reads the controller itself. Mute (Alt+F4) closes it. |
| Kodi | ✕ selects, ○ goes back. During a video, □ opens the menu for audio and subtitles. |
| Spotify | Left stick moves the pointer, ✕ clicks, □ plays or pauses, L1/R1 skip, L2/R2 change volume, △ searches. A card lists these; Options hides it. |
| Power, Display, Bluetooth, Audio Lab | D-pad picks and changes, ✕ selects, ○ closes. Restart, shut down and BIOS ask for a second press. |
| PlayStation pad | Mute closes the app in front. PS shows your open apps: pick one with Left/Right or the left stick, then press PS again or ✕ to switch (○ cancels). Pressing PS twice goes back to the previous app. You can also hold PS, pick, and let go. Swiping the touchpad changes volume. Its mic works over Bluetooth, as "Headset Microphone", with DS4Windows' noise suppression off so it hears you from the couch. The pad turns off after 15 minutes idle; PS wakes it. Its light flashes red at 20% battery. |

When a pad connects, drops or runs low on battery, a small card says so at the top right, without Windows' chime.

### Voice commands

Turn on voice commands (asked in setup's extras, or `"voice_commands": true`) and talk to the pad: **"hey console,
pause"**, "turn it up", "volume 30", "skip forward 30 seconds", "next episode", "subtitles", "open YouTube", "switch
to Spotify", "close YouTube", "go home", "search for The Office", "what time is it", "battery". **"Hey console, what
can I say"** shows the commands that work in the app in front, and **"show me the controls"** shows its buttons; any
button or "hide" closes the card. Each command shows a line at the top right with what it heard and did, or "didn't
catch that". For 8 seconds after a command you can say the next one without "hey console".

- **Typing by voice:** "hey console, type hello there" types those words into the box that has focus. "Hey console,
  start typing" (or "dictate") starts voice typing, like R3, and it stops when you stop talking.
- **Volume** is Windows' own, so it works in every app; it moves 10 at a time, 20 for "a lot".
- **Sleep** waits 5 seconds, so "cancel" or any button stops it. **Shut down** and **restart** always ask first:
  press ✕ or say "console, yes" within 10 seconds, otherwise nothing happens.
- **The TV's own remote** ("turn off the TV") isn't set up yet: it needs pairing at the TV once.
- A few Hindi and Hinglish phrases ("awaaz kam karo", "YouTube kholo", "band karo") are in too. The speech model only
  writes English, so they work when it hears them as those words.

It listens on the pad's mic for the word "console" with [Vosk](https://alphacephei.com/vosk/) (small and cheap enough
to run all the time, about 120 MB), then Parakeet, the same model as voice typing, writes down the phrase. It acts
only when the phrase starts with "hey console" and matches a command; everything runs on this PC and nothing is saved
or sent anywhere. The pad's mic stays on while it listens, so the battery runs down a little faster; it's off unless
you turn it on.

The commands are in [commands.txt](files/apps/commands.txt): what people say, and what that does in each app (keys,
media keys, volume, opening a tile, and so on). The format is explained at the top. To add your own or change one, put
lines in the same format in `C:\ProgramData\my-console\commands.txt`; they win over the shipped ones and count right
away. The controls card's text is in [controls.txt](files/apps/controls.txt).

With Nintendo's official GameCube controller adapter plugged in, setup gives it Windows' WinUSB driver (as Zadig does), so
Dolphin and games that support the adapter directly see its four ports. Plug it in before running setup, or run setup
again after. It still won't show in Windows' game controller list; that's how this adapter works. `"gamecube_adapter":
false` leaves it alone.

With an Xbox pad (`"controller": "xbox"`), setup skips DS4Windows and HidHide. Everything else works through XInput,
except the PlayStation row above and the battery badge.

## Your own settings

Your answers are in `C:\ProgramData\my-console\settings.json`. Any option in [defaults.psd1](defaults.psd1) can go
there too, for example `"sleep_minutes": 60` or `"spotify": false`.

- **More Media tiles** go in `C:\ProgramData\my-console\media.json`, in the format of
  [entries.json](files/playnite/ConsoleMedia/entries.json). Add `"sort": "03"` to move a tile forward,
  `"row": "Utilities"` to put it there, and `"pad": true` if the app reads the controller itself.
- **A private repo** with `settings.json`, `media.json` and an `assets` folder, cloned as `private` next to
  `setup.ps1`, keeps your setup in git. On a new install, `assets\audiolab` (`upmix.ini`, `custom.txt`, `room.txt`
  from `C:\ProgramData\AudioLab`) brings back your sound tuning, and `assets\screensaver\hidden.txt` the photos you hid.
- **Moving from another PC:** run `tools\capture.ps1` there in an admin PowerShell and give setup the `.tgz` it
  writes. That file holds your sign-ins, so keep it private.

- **Menu sounds:** to use a sound pack instead of my-console's own, put its files in `assets\sounds` or set
  `"menu_sounds"` to a folder or an https link to a .zip. Name the files `navigation` (moving), `activation`
  (selecting) and `CloseAdditionalView` (going back), as .wav, .ogg, .mp3 or .flac.

## Update

Open Playnite > Utilities > **Update my-console**. It installs the newest release, keeps your answers and your
changes, and runs as a scheduled task, so there's no admin prompt. To take the newest app versions instead of the
tested ones, set `"pinned": {}` in `settings.json`.

## Undo or uninstall

Setup makes a System Restore point before its first run, and that is the quickest way back.

Otherwise, run this in an admin PowerShell, then restart:

```powershell
C:\ProgramData\my-console\app\tools\undo.ps1
```

It puts back the registry values setup changed (shell, automatic sign-in and the rest), removes its scheduled
tasks and its folders under `C:\ProgramData`. It leaves the apps installed (uninstall them in Settings > Apps), and
the console account keeps its blank password until you set one. Setup has kept this record since 0.15; changes made
by an older version aren't in it. Startup apps it turned off come back in Task Manager > Startup apps.

## Something not working?

**Black screen in Playnite.** A leftover filter can hide every game. Close Playnite, then delete the
`FilterSettings` block in `%AppData%\Playnite\fullscreenConfig.json`.

**The controller does nothing.** Check that DS4Windows is running (it starts minimized after Playnite). If the pad
stopped working after sleep, restart the PC.

**No sound, or stereo only.** Run setup with the TV on, then use Audio Lab's check. On plain ARC, Atmos isn't
possible and the sound stays stereo PCM.

**The boot logo doesn't show.** On some boards (the ASUS Pro B550M-C, for one) set Boot Option #1 to HackBGRT and
turn Boot Logo Display off in the BIOS. Secure Boot and BitLocker must be off.

**Something else.** Look in `C:\ProgramData\my-console\logs`, then
[open an issue](https://github.com/krishneel94/my-console/issues) with the log attached.

## Limitations

- It's built for one PC dedicated to the TV, not a computer you also use at a desk.
- Button layouts are tuned for a PS5 DualSense; other pads are untested.
- Dolby Atmos needs eARC and an Atmos soundbar or receiver.

## Credits

my-console installs and builds on these projects:

- [Playnite](https://github.com/JosefNemec/Playnite) by Josef Nemec, with [Selene](https://github.com/mattxslv/Selene)
  by mattxslv and darklinkpower's [Playnite extensions](https://github.com/darklinkpower/PlayniteExtensionsCollection)
- [Firefox](https://www.firefox.com) by Mozilla and [uBlock Origin](https://github.com/gorhill/uBlock) by Raymond Hill
- [NuvioDeck](https://github.com/kllakm/NuvioDeck) by kllakm, and [mpv](https://mpv.io), its video player and the Browser's
  (Windows builds by [shinchiro](https://github.com/shinchiro/mpv-winbuild-cmake))
- [JoyXoff](https://joyxoff.com) by Diego Ferracini
- [DS4Windows](https://github.com/hbashton/DS4Windows) (hbashton's version 5, with VIIPER), and
  [HidHide](https://github.com/nefarius/HidHide) by Nefarius
- [VacuumTube](https://github.com/shy1132/VacuumTube) by shy1132
- [Parakeet](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v2) by NVIDIA, run with [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx)
  by k2-fsa, and [Vosk](https://alphacephei.com/vosk/) by Alpha Cephei (offline speech to text)
- [Equalizer APO](https://sourceforge.net/projects/equalizerapo/) by Jonas Thedering
- [HackBGRT](https://github.com/Metabolix/HackBGRT) by Metabolix, [ViVeTool](https://github.com/thebookisclosed/ViVe)
  by thebookisclosed, and Windows Update Blocker by [Sordum](https://www.sordum.org)
- [Sunshine](https://github.com/LizardByte/Sunshine) and [Moonlight](https://moonlight-stream.org) by LizardByte and the Moonlight team, with
  [ViGEmBus](https://github.com/nefarius/ViGEmBus) by Nefarius, and [Tailscale](https://tailscale.com)
- [Nuvio Live Sports](https://github.com/rajhodedara/live-sport-plugin) by rajhodedara, on [Node.js](https://nodejs.org)
- [llama.cpp](https://github.com/ggml-org/llama.cpp), [llama-swap](https://github.com/mostlygeek/llama-swap), [Open WebUI](https://github.com/open-webui/open-webui)
  and [uv](https://github.com/astral-sh/uv), for the local AI
- [RustDesk](https://github.com/rustdesk/rustdesk), [Kodi](https://kodi.tv) and Spotify

Building and releasing are covered in [CONTRIBUTING.md](CONTRIBUTING.md).

## License

GPL-3.0, the same as NuvioDeck, which the NuvioDeck patch modifies.

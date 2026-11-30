# my-console

Turns a Windows PC into a living-room console: it boots straight into Playnite, a controller (PlayStation, Switch or
any Xbox-style pad) drives everything, and the TV's soundbar gets proper surround. One setup on the PC itself, safe to run again; updates
come from GitHub releases.

![Playnite fullscreen, games](docs/playnite-games.jpg)

> **Status:** this setup is new and hasn't been run on a blank PC yet.

## Install

1. Sign in on the PC with the account that will use the TV (a local account; it will sign in automatically).
2. Open PowerShell as administrator (right-click Start > Terminal (Admin)) and paste:

   ```powershell
   irm https://raw.githubusercontent.com/krishneel94/my-console/main/install.ps1 | iex
   ```

   Or download `my-console-<version>.zip` from [Releases](../../releases), unzip it and double-click `setup.cmd`.
3. Answer a few questions (all optional): your controller type, the name on the Playnite profile, a lock-screen greeting, a Google Photos
   album for the screensaver, a boot intro and logo, whether to turn off Windows Update, RustDesk and SSH access.
4. Restart when it's done. Then follow the one-time steps it prints (Dolby Atmos switch, Equalizer APO).

Run it again any time; it only changes what isn't set up yet. `setup.cmd -Configure` (in `C:\ProgramData\my-console\app`)
asks the questions again.

## Updates

Playnite > Media > **Update my-console** installs the newest release, keeping your answers and everything you
changed on the PC. It runs through a scheduled task, so no admin prompt.

## What you get

**Boot and shell**
- Signs in automatically as an administrator with no password (both asked; a blank password only works at the PC
  itself, never over the network).
- Optional intro, then Playnite fullscreen with the Solaris theme, horizontal layout. Explorer starts behind it, so
  Store apps, Settings and notifications still work; the taskbar auto-hides, the desktop is black with no icons.
- Quiet sign-in screen, only the startup apps a TV needs (the rest are disabled the Task Manager way).
- Optional boot logo (HackBGRT), optional Windows Update off, and Windows' Xbox mode switched on with ViVeTool.

**Controllers**
- Setup asks which kind you use:
  - `playstation`: DualSense, DualShock 4 and Switch pads go through DS4Windows (with ViGEmBus and HidHide), so games
    and apps see an Xbox controller and never the same pad twice. DS4Windows starts minimized after Playnite.
    NuvioDeck and Longshot show PlayStation button icons.
  - `xbox`: any XInput pad (Xbox, 8BitDo in X-input mode, ...) works as is, so none of that gets installed and
    NuvioDeck keeps its Xbox icons.

**Apps**
- Playnite's Media row: NuvioDeck, YouTube, Spotify, Kodi (if installed), Audio Lab, NuvioDeck Patch and Update.
- NuvioDeck with controller fixes for the player's audio and subtitle menus (and PlayStation button icons for
  PlayStation pads). The patch re-applies itself after NuvioDeck updates.
- Mouse pointer auto-hide in NuvioDeck; a screensaver that streams a shared Google Photos album (LB+RB hides a photo).

![Playnite fullscreen, media](docs/playnite-media.jpg)

**Sound**
- "Dolby Atmos for Home Theater" sends everything to the TV as lossless Dolby MAT; an eARC TV passes it to the
  soundbar. Real 5.1/7.1 stays discrete.
- Equalizer APO upmixes stereo-only apps (YouTube, Spotify, web streaming) to every speaker.
- Audio Lab (Playnite > Media) tests each speaker, shows what every app is playing, tunes the upmix and has a
  lip-sync clip.

**Power**
- Sleeps after 30 minutes idle, wakes with Wake-on-LAN.

## Your own setup

- **Settings** are in `C:\ProgramData\my-console\settings.json`; `defaults.psd1` lists every option (any of them
  can be overridden there, e.g. `"sleep_minutes": 60` or `"spotify": false`).
- **Private repo**: keep `settings.json` and an `assets\` folder (`intro.frames`, `bootlogo.png`, `media\<tile>\`
  art) in a private repo cloned as `private\` next to `setup.ps1`; setup imports it.
- **Extra Media tiles**: `C:\ProgramData\my-console\media.json`, same format as
  `files\playnite\ConsoleMedia\entries.json`.
- **Snapshot**: to copy your Playnite library, DS4Windows and JoyXoff profiles and sign-ins from a PC that's already
  set up, run `tools\capture.ps1` there (admin PowerShell) and give setup the `.tgz` it makes. It holds sign-ins:
  keep it private.

## Notes

- Some boards (e.g. ASUS Pro B550M-C) need BIOS > Boot Option #1 = HackBGRT for the boot logo, and Boot Logo Display
  off to hide their own logo.
- With the TV off, setup can't find the TV's sound output: run it again with the TV on.
- `setup.cmd -Only sound` runs just the matching steps (`steps\`); logs are in `C:\ProgramData\my-console\logs`.
- SSH (asked during setup) uses its own admin account with key login only, on Private networks.
- Releases: bump `VERSION`, commit, push, then `GITHUB_TOKEN=... tools/release.sh` (Linux/WSL; builds the NuvioDeck
  keyboard-fix DLLs too). `tools/build-nuviodeck-ps.sh` rebuilds the hint-bar classes when NuvioDeck changes them.

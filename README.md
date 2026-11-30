# my-console

Turns a Windows PC into a living-room console and rebuilds the same setup on another PC with one command.
It snapshots a PC that's already set up, then replays it onto a new one with Ansible over SSH (from Linux or WSL).

![Playnite fullscreen, games](docs/playnite-games.jpg)

## What you get

**Boot and shell**
- Signs in automatically with no password (local only; SSH still uses a key).
- Boots into an optional intro, then Playnite fullscreen (horizontal layout). Explorer starts behind Playnite so Store apps,
  Settings and notifications keep working; the taskbar auto-hides and desktop icons are hidden.
- Only the startup apps a TV needs run; the rest are disabled the Task Manager way.
- Optional boot logo (HackBGRT). Windows Update is blocked (Windows Update Blocker), and Windows' Xbox mode is
  switched on with ViVeTool.

**Controllers**
- ViGEmBus, HidHide, DS4Windows and JoyXoff with your profiles; controller drivers exported from the source PC.
- DS4Windows starts 20 s after sign-in so its window never covers Playnite.

**Apps**
- Playnite with its library, themes, extensions and art, plus entries for NuvioDeck, Spotify, Audio Lab and NuvioDeck Patch.
- NuvioDeck (latest release), with:
  - a keyboard fix: stand-in `xinput1_4.dll`/`winmm.dll` hide the controller from NuvioDeck while the JoyXoff keyboard is open;
  - a patch for PlayStation button glyphs and D-pad focus in the player's audio-track list. It re-applies itself after
    NuvioDeck updates (startup and daily), or on demand from Playnite.
- Mouse pointer auto-hide in Nuvio/NuvioDeck, Spotify, RustDesk.
- Screensaver that streams a shared Google Photos album without saving anything (LB+RB hides a photo).

![Playnite fullscreen, media](docs/playnite-media.jpg)

**Sound**
- Windows "Dolby Atmos for Home Theater" sends all audio to the TV as lossless Dolby MAT; an eARC TV passes it to the
  soundbar. Real 5.1/7.1 stays discrete.
- Equalizer APO upmixes stereo-only apps (YouTube, Spotify, web streaming) to every speaker.
- Audio Lab (in Playnite) tests each speaker, shows what every app is playing, tunes the upmix and has a lip-sync clip.

![Audio Lab](docs/audio-lab.jpg)

**Power**
- Sleeps after 30 minutes idle, wakes with Wake-on-LAN.

## Use

```bash
./setup.sh                        # Ansible venv, keyboard-fix DLLs, files/bootstrap-newpc.ps1
$EDITOR private/inventory.ini     # the PC to copy from
./capture.sh                      # snapshot it into files/captured.tgz
```

On the new PC, signed in once as its everyday user, in an elevated PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File bootstrap-newpc.ps1   # OpenSSH, an SSH admin and your key
```

Then:

```bash
./rollout.sh <new-pc-ip> <ssh-admin> <desktop-user>
RUSTDESK_PASSWORD='...' ./rollout.sh ...        # also set a permanent RustDesk password
./rollout.sh ... -e enable_surround=false       # skip a part
./rollout.sh ... -e force_settings=true         # restore profiles and settings again
./rollout.sh --configure                        # change your personal settings
```

The first run asks for a few personal settings (Playnite profile name, lock-screen greeting, screensaver album link,
intro and boot logo files) and saves them in `private/settings.yml`. Leave any of them blank to skip it.
Toggles, pinned versions and checksums are in `group_vars/all.yml`.

Re-runs are safe. Profiles, the Playnite library and sign-ins are restored once per PC so changes made there are kept.

## Files that stay local

- `files/captured.tgz`: the snapshot. It includes app sign-ins and API keys, so it is git-ignored. Back it up.
- `private/`: inventory, personal settings and assets. Git-ignored here; keep it in a private repo of its own.
- `files/bootstrap-newpc.ps1`: generated with your SSH public key.

## After setup

A few things need one click on the PC; the end of each run lists them:
1. Settings > System > Sound > the TV > Spatial sound = Dolby Atmos for Home Theater.
2. `C:\Program Files\EqualizerAPO\DeviceSelector.exe`: tick the TV output, OK, restart.
3. Some boards (e.g. ASUS Pro B550M-C) need BIOS > Boot Option #1 = HackBGRT for the boot logo, and Boot Logo Display
   off to hide their own logo.

## Notes

- Re-run `./capture.sh` after changing Playnite or controller profiles so new PCs get the change.
- The run reboots once if a driver asks for it (`allow_reboot`).
- With the TV off during a run, sound setup can't find the TV. Re-run, or set `-e audio_output_match=SAMSUNG`.
- `./build-nuviodeck-ps.sh` rebuilds the NuvioDeck hint-bar classes if a release changes that part.
- Keyboard-fix logging: `GATE_LOG=1 ./setup.sh`, log at `C:\Users\Public\nuvio-gate.log`.

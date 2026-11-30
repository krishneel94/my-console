# controller-pc

Copy a living-room Windows PC to any new Windows PC with one command: controller stack, apps, couch tweaks and surround sound.
It runs Ansible over SSH from Linux or WSL.

## What it sets up

| Piece | How |
|---|---|
| **ViGEmBus, HidHide** | Latest release from Nefarius' GitHub, installed silently. |
| **.NET Desktop Runtime** | The version DS4Windows needs (read from its runtimeconfig). |
| **Xbox / other controller drivers** | Exported from the source PC with `pnputil /export-driver`, then re-added. |
| **DS4Windows** | Exact program folder plus profiles. |
| **HidHide config** | The same whitelisted apps. The same controller models are hidden (matched by VID/PID). Cloak is turned on. |
| **JoyXoff** | Captured installer, or a folder copy plus the service. Then your profiles (`bindings.bin`, `pfslist.bin`, ...). |
| **Logon tasks** | For example "Start Controller Support". Re-created for the new user, along with any scripts they call. |
| **Playnite** | Program, library, themes and extensions (AddNuvio / AddNuvioDeck / AddLongshot / AddOnePace). Startup shortcut. |
| **NuvioDeck** | Latest MSI from GitHub, checksum-verified. Settings and sign-in are restored. |
| **NuvioDeck keyboard fix** | Stand-in `xinput1_4.dll` / `winmm.dll` (`files/apps/nuviodeck-gate`) in the NuvioDeck folder. They hide the controller from NuvioDeck while the JoyXoff on-screen keyboard is open, and always hide Select, so typing doesn't move the UI underneath. |
| **NuvioDeck patch** | `files/nuviodeck/patch.ps1` gives NuvioDeck PlayStation glyphs (hint bar and video player) and fixes D-pad focus in the player's audio-track list. A SYSTEM task re-applies it at startup and daily, so NuvioDeck updates are re-patched on their own; **Playnite > Media > NuvioDeck Patch** runs it now. The player part is a text patch; the hint bar uses prebuilt classes swapped in only if the release's originals are unchanged (`./build-nuviodeck-ps.sh` rebuilds them otherwise). The original jar is kept in `C:\ProgramData\NuvioDeckPatch\backup`. Toggle: `nuviodeck_patch`. |
| **Mouse auto-hide** | `NuvioCursorHide` hides the pointer in Nuvio / NuvioDeck after 3 s still. |
| **Album screensaver** | Streams a shared Google Photos album with nothing saved to disk. LB+RB hides the current photo. |
| **Console-style sign-in** | The desktop user signs in automatically with no password. Playnite replaces Explorer as that user's shell; other accounts keep Explorer. Blank passwords only work at the PC, never over the network. |
| **SSH admin** | `bootstrap-newpc.ps1` creates a dedicated local admin (default `krish`, hidden from the sign-in screen). It has a random, never-shown password and is used only with your key. |
| **RustDesk** | Latest release, installed as a service. The new PC's ID is printed at the end. The permanent password comes from `RUSTDESK_PASSWORD` at run time. RustDesk config is never copied, because it holds a per-PC ID and keys. |
| **Boot intro** | A 5-second waving red-on-black Straw Hat flag (`files/apps/intro.frames`, plain JPEG frames, so no codecs are needed) plays before Playnite. Any button skips it. `ConsoleIntro` is the user's shell and starts Playnite. |
| **Boot logo** (optional) | HackBGRT replaces the Windows boot logo with your `boot_logo_image`. It changes boot entries, so it only runs when that is set, and refuses to run with Secure Boot or BitLocker on. Undo with `C:\ProgramData\HackBGRT\setup.exe batch uninstall`. |
| **Sleep / wake** | Sleeps after 30 min idle (`sleep_after_minutes`), even with the HDMI audio stream held open; playing video still keeps it awake. Wake-on-LAN (magic packet only); the MAC address is printed at the end for a phone WoL app. |
| **Surround sound** | Windows **Dolby Atmos for Home Theater** sends every app's audio to the TV as lossless Dolby MAT over HDMI; an eARC TV passes it to the soundbar/AVR (measured ~600 ms less delay than the old VB-CABLE + Dolby Digital encoder route, which was removed). **Equalizer APO** upmixes stereo-only streams (YouTube, Prime web, Spotify) to all speakers; real 5.1/7.1 passes untouched (`files/apps/eqapo-upmix.txt`). Two one-time clicks remain (turning on Atmos, attaching Equalizer APO); the run's summary lists them. |
| **Audio Lab** | A controller-friendly sound panel in Playnite > Media: speaker-by-speaker test (generated in the app), live per-app levels, stereo-upmix centre/surround/sub levels (rewrites the Equalizer APO config live), a lip-sync flash+beep clip (`files/apps/synctest.mp4`), and "fix sound". Works without any agent. |

Everything is idempotent. Settings (DS4Windows/JoyXoff profiles, Playnite library, NuvioDeck sign-in, screensaver hide list) are restored **once per PC**, so re-runs never clobber changes made on that PC. Use `-e force_settings=true` to redo them.

## Use

```bash
./setup.sh                 # venv + Ansible + zig, builds the keyboard-fix DLLs, writes files/bootstrap-newpc.ps1
$EDITOR private/inventory.ini   # your source PC (created from inventory.example.ini)
./capture.sh               # snapshot the source PC -> files/captured.tgz (read-only on the source)
```

On the **new PC**, signed in once as the person who'll use it, in an elevated PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File bootstrap-newpc.ps1   # OpenSSH + SSH admin "krish" + your key (-SshUser to change)
```

Then from here:

```bash
RUSTDESK_PASSWORD='...' ./rollout.sh <new-pc-ip> krish <desktop-user>   # password optional
./rollout.sh 192.168.1.80 admin player -e enable_surround=false      # skip a part
./rollout.sh 192.168.1.80 admin player -e force_settings=true        # re-restore settings
```

Toggles: `enable_playnite`, `enable_nuviodeck`, `nuviodeck_patch`, `enable_spotify`, `enable_surround`, `enable_rustdesk`, `enable_sleep`, `kiosk_autologon`, `kiosk_passwordless`, `kiosk_playnite_shell`, `capture_playnite` (on `./capture.sh`).
Pinned versions and URLs are in `group_vars/all.yml`.

## Secrets

Nothing secret lives in this repo.

- **The capture can contain secrets.** `files/captured*` includes the Nuvio/NuvioDeck sign-in, debrid API keys, the screensaver album link and Playnite's library. It is git-ignored, written `chmod 600`, and only ever copied to the PCs you roll out to.
- **Personal things live in `private/`** (git-ignored): `inventory.ini` (IPs, user names), `settings.yml` (name, greeting, album link, intro and boot-logo paths) and their assets. `./rollout.sh` asks for the settings on first run (`--configure` to change them). Keep `private/` in its own private repo.
- **The SSH key is injected, not committed.** `files/bootstrap-newpc.ps1` is generated from your public key and is git-ignored.
- **The album link has two sources.** It comes from the capture, or from `-e album_link=...` at run time.

## Notes and troubleshooting

- **Surround needs a Dolby Atmos (MAT) capable output.** The run picks the HDMI output that accepts Dolby MAT/TrueHD (or Dolby Digital, else the first real output) and makes it the default. If the TV is off during the run, re-run, or pick one with `-e audio_output_match=SAMSUNG`.
- **Driver reboots.** HidHide, ViGEmBus and some drivers ask for a reboot. The run reboots once (`allow_reboot`) and finishes.
- **Check what an app really outputs.** Open Audio Lab: "Playing now" shows each app's levels per channel, and whether its surround channels carry sound.
- **Keyboard-fix diagnostics.** Build with `GATE_LOG=1 ./setup.sh` to get `C:\Users\Public\nuvio-gate.log` on the PC.
- **Updates and the keyboard fix.** NuvioDeck updates keep the stand-in DLLs. After a big Windows update, re-run the rollout to refresh `winmm_sys.dll`.
- **Boot logo on ASUS boards.** Some ASUS boards (e.g. Pro B550M-C) move new boot entries behind Windows. Set **BIOS → Boot → Boot Option #1 = HackBGRT** once; `setup.exe batch show-boot-log` shows whether it ran.
- **After changing Playnite** (themes, art, extensions, theme settings), re-run `./capture.sh` so new PCs get it. Everything under `%APPDATA%\Playnite` travels with the capture.
- **Not handled.** Windows sound-output settings on the TV side (eARC mode, passthrough) and the TV's own EDID.

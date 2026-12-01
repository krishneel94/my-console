# my-console

Sets up a Windows PC as a living-room console. It boots into Playnite in fullscreen and you run everything with a
controller. With an Atmos soundbar or receiver, all sound goes out as Dolby Atmos.

![Playnite fullscreen, games](docs/playnite-games.jpg)

## Install

1. Sign in on the PC with the local account that will use the TV.
2. Open Terminal (Admin) from the Start button's right-click menu and paste:

   ```powershell
   irm https://raw.githubusercontent.com/krishneel94/my-console/main/install.ps1 | iex
   ```

   You can also download `my-console-<version>.zip` from [Releases](../../releases), unzip it and run `setup.cmd`.
3. Answer the questions. Every one has a default; blank answers skip things like the boot logo or the screensaver.
4. Restart, then do the one-time steps it prints at the end (switching on Dolby Atmos, attaching Equalizer APO).

You can run setup again whenever you like. It skips whatever is already done. To change your answers, run
`C:\ProgramData\my-console\app\setup.cmd -Configure`.

## Updates

Open Playnite > Media > Update my-console. It installs the newest release and keeps your answers and anything you
changed on the PC. It runs as a scheduled task, so there's no admin prompt.

## What it sets up

### Boot

The PC signs in by itself and goes straight into Playnite fullscreen (Solaris theme, horizontal layout), after an
intro if you give it one. Setup asks before making the account an administrator with no password. A blank password
only works at the PC, never over the network.

Explorer still starts behind Playnite, so Store apps, Settings and notifications work. The taskbar auto-hides, the
desktop is black, and launchers such as Steam and OneDrive no longer start at sign-in (re-enable them in Task Manager).

It can also put your own logo on the boot screen (HackBGRT), turn off Windows Update, and switch on Windows' Xbox mode
with ViVeTool.

### Controllers

Setup asks which controller you use. PlayStation and Switch pads go through DS4Windows, so games see an Xbox
controller, and HidHide stops them seeing the pad twice. DS4Windows starts minimized once Playnite is up. Xbox pads,
or anything else that speaks XInput, work without any of that.

### Apps

Playnite gets a Media row with NuvioDeck, YouTube, Spotify, Kodi (if you have it), Audio Lab, and tiles for the
NuvioDeck patch and for updates.

The mouse pointer hides itself in NuvioDeck, and the screensaver streams a shared Google Photos album (LB+RB hides a
photo you don't want).

![Playnite fullscreen, media](docs/playnite-media.jpg)

### NuvioDeck patch

Out of the box, NuvioDeck's audio and subtitle menus don't work with a controller. You can scroll the list, but
pressing A (or X on a PlayStation pad) closes the menu without picking anything. There are two causes. The player
rebuilds the audio list on every playback update, which drops the highlighted row. And while you use a controller,
NuvioDeck sends fake mouse input to the top-left corner of the screen, which steals focus. The patch keeps the
highlighted row in place and ignores mouse input in that corner. With a PlayStation pad it also swaps the Xbox button
icons in the player and the hint bar for PlayStation ones.

It works by editing NuvioDeck's app jar, and keeps the original in `C:\ProgramData\NuvioDeckPatch\backup`. Each edit
first checks that the code it replaces is still there. If a NuvioDeck update changes that code, that edit is skipped
and noted in `patch.log`, and the rest still goes in.

A scheduled task runs the patch at startup and every day at 4am, so a NuvioDeck update gets patched within a day. If
NuvioDeck is open at the time, it waits for the next run. To patch right away, open Playnite > Media > NuvioDeck
Patch, which closes NuvioDeck first. To undo it, copy the jar from the backup folder over the one in
`C:\Program Files\NuvioDeck\app`, or reinstall NuvioDeck.

Setup also adds a small keyboard fix: while NuvioDeck's on-screen keyboard is open, NuvioDeck doesn't see the
controller.

### Sound

This part is built for a soundbar or AV receiver with Dolby Atmos, connected to the TV's eARC port or straight to the
PC. Windows' "Dolby Atmos for Home Theater" then wraps all of the PC's audio in Dolby MAT, a lossless Dolby format
that eARC carries, so whatever plays (stereo, 5.1 or 7.1) reaches the soundbar with its channels intact. Equalizer
APO spreads stereo apps like YouTube and Spotify across all the speakers.

Without that (no Atmos device, or a TV with plain ARC, which can't carry MAT), setup only makes the TV or receiver the
default output and the sound stays normal PCM.

Audio Lab (in Media) plays a test sound on each speaker, shows what every app is sending, sets the upmix levels and
has a lip-sync clip.

### Power

The PC sleeps after 30 minutes and wakes with Wake-on-LAN.

## Your own settings

Your answers are saved in `C:\ProgramData\my-console\settings.json`. Any option in `defaults.psd1` can go there too,
for example `"sleep_minutes": 60` or `"spotify": false`.

To keep them in git, make a private repo with `settings.json` and an `assets` folder (`intro.frames`, `bootlogo.png`,
and art in `media\<tile name>\`) and clone it as `private` next to `setup.ps1`. Setup picks it up from there.

More Media tiles go in `C:\ProgramData\my-console\media.json`, in the same format as
`files\playnite\ConsoleMedia\entries.json`.

To bring your Playnite library, controller profiles and sign-ins from a PC that's already set up, run
`tools\capture.ps1` on it in an admin PowerShell and give setup the `.tgz` file it writes. That file contains your
sign-ins, so keep it to yourself.

## Notes

On some boards (the ASUS Pro B550M-C, for one) the boot logo only shows after you set Boot Option #1 to HackBGRT in
the BIOS and turn Boot Logo Display off.

Setup finds the sound output through the TV, so run it with the TV on.

`setup.cmd -Only sound` runs only the steps in `steps\` whose names match. Logs go to
`C:\ProgramData\my-console\logs`.

If you give setup an SSH public key, it makes a separate admin account that only accepts that key, reachable on
private networks.

To publish a release, bump `VERSION`, commit and push, then run `GITHUB_TOKEN=... tools/release.sh` from Linux or WSL.
It also builds the DLLs for NuvioDeck's keyboard fix. `tools/build-nuviodeck-ps.sh` rebuilds the hint-bar classes when
a NuvioDeck release changes them.

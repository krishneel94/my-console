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

NuvioDeck's player menus run in an Edge (WebView2) overlay on top of the video. Controller-to-mouse tools like
JoyXoff can treat that overlay as Edge and apply their Edge profile, which sends mouse input into the player while
you use the controller. That knocks the audio and subtitle menus out of controller mode, so pressing A or X closes
them without picking anything. NuvioDeck also loses the highlighted row in the audio list on every playback update.
The patch fixes both, and with a PlayStation pad it shows PlayStation button icons. It also stops JoyXoff's on-screen
keyboard and NuvioDeck from both reacting to the same button press.

The patch keeps a copy of the original and re-applies itself after NuvioDeck updates. To run it right away, use the
NuvioDeck Patch tile in Media.

### Sound

This part is built for a soundbar or AV receiver with Dolby Atmos, connected to the TV's eARC port or straight to the
PC. Windows' "Dolby Atmos for Home Theater" then wraps all of the PC's audio in Dolby MAT, a lossless Dolby format
that eARC carries, so games, browsers and apps reach the soundbar with their channels intact. Equalizer APO spreads
front left/right sound to the centre, surrounds and sub, so YouTube and Spotify fill the room.

Kodi and NuvioDeck send a movie's own Dolby or DTS track to the soundbar untouched (passthrough), so Atmos films keep
their height channels and skip the upmix. During those, use the TV remote for volume; Windows can't change it.

Without an Atmos device (or with a TV that only has plain ARC, which can't carry MAT), setup only makes the TV or
receiver the default output and the sound stays normal PCM.

Audio Lab (in Media) plays a test sound on each speaker, shows what every app is sending, has upmix presets and an
on/off comparison, checks that the upmix reaches the right speakers, and has a lip-sync clip.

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

## Credits

my-console installs and builds on other people's work. Thanks to everyone behind these projects:

- [Playnite](https://github.com/JosefNemec/Playnite) by Josef Nemec, with the [Solaris](https://github.com/And360red/Solaris)
  theme by And360red, [Theme Options](https://codeberg.org/ashpynov/ThemeOptions) by ashpynov, and Extra Metadata
  Loader and Tools from darklinkpower's [Playnite extensions](https://github.com/darklinkpower/PlayniteExtensionsCollection)
- [NuvioDeck](https://github.com/kllakm/NuvioDeck) by kllakm, which the NuvioDeck patch modifies, and
  [mpv](https://mpv.io), its video player
- [JoyXoff](https://joyxoff.com) by Diego Ferracini
- [DS4Windows](https://github.com/schmaldeo/DS4Windows) (schmaldeo's fork), and [ViGEmBus](https://github.com/nefarius/ViGEmBus)
  and [HidHide](https://github.com/nefarius/HidHide) by Nefarius
- [VacuumTube](https://github.com/shy1132/VacuumTube) by shy1132
- [Equalizer APO](https://sourceforge.net/projects/equalizerapo/) by Jonas Thedering
- [HackBGRT](https://github.com/Metabolix/HackBGRT) by Metabolix, [ViVeTool](https://github.com/thebookisclosed/ViVe) by
  thebookisclosed, and Windows Update Blocker by [Sordum](https://www.sordum.org)
- [RustDesk](https://github.com/rustdesk/rustdesk), [Kodi](https://kodi.tv) and Spotify
- For building: [Zig](https://ziglang.org) for the DLLs, and [Kotlin](https://github.com/JetBrains/kotlin) with a JDK from
  [Adoptium](https://adoptium.net) for NuvioDeck's hint-bar classes

## License

GPL-3.0, the same as NuvioDeck, which the NuvioDeck patch modifies.

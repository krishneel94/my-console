# my-console

Sets up a Windows PC as a living-room console. It boots into Playnite in fullscreen and you run everything with a
controller. With an Atmos soundbar or receiver, all sound goes out as Dolby Atmos.

It's meant for a PC that sits by the TV and does nothing else. By default the account signs in by itself with no
password (setup asks first), and the desktop, taskbar and startup apps are stripped back, so don't run it on a
computer you also use at a desk.

> **Beta:** my-console makes big changes to Windows and hasn't been tried on many PCs yet, so releases are
> pre-releases until 1.0. If something breaks, please [open an issue](https://github.com/krishneel94/my-console/issues).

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

Setup installs the exact app and driver versions tested for each release (listed under `pinned` and
`playnite_addons` in `defaults.psd1`), and checks each file's sha256 before running it. Apps already on the PC are
left as they are. To take the newest releases instead, set `"pinned": {}` in your settings.

## What it sets up

### Boot

The PC signs in by itself, at boot and after sleep, and goes straight into Playnite fullscreen with the
[Selene](https://github.com/mattxslv/Selene) theme, after an intro if you give it one. Selene's home has a tab for
each row (Games, Media, Utilities), and View opens the whole library as a grid. Name its profile in setup
(`console_name`), since Selene's own keyboard has no "&". Setup asks before making the account an administrator with
no password. A blank password
only works at the PC, never over the network.

Explorer still starts behind Playnite, so Store apps, Settings and notifications work. The taskbar auto-hides, the
desktop is black, and launchers such as Steam and OneDrive no longer start at sign-in (re-enable them in Task Manager).

It can also put your own logo on the boot screen (HackBGRT), turn off Windows Update, and switch on Windows' Xbox mode
with ViVeTool.

### Controllers

Setup asks which controller you use. PlayStation and Switch pads go through DS4Windows, so games see an Xbox
controller, and HidHide stops them seeing the pad twice. DS4Windows starts minimized once Playnite is up. Xbox pads,
or anything else that speaks XInput, work without any of that.

JoyXoff turns the pad into a mouse and keyboard in apps that don't support it: the left stick moves the pointer, A
clicks and B goes back. L3+Start opens my-console's on-screen keyboard in any app, and L3+X opens JoyXoff's, which
also works on the sign-in screen and admin prompts. Its profiles are text files in `files\joyxoff` (yours can go in
`private\joyxoff`). Setup imports them, and `tools\joyxoff-export.ps1` writes back changes you make in JoyXoff's window.
Games are left alone: the first time Playnite starts one, it gets an empty JoyXoff profile, so the sticks only drive
the game while it's in front. The touchpad still works as a mouse there, and other apps keep their controls after Alt+Tab. Windows doesn't count the pad as
activity by itself, so the on-screen keyboard's helper tells it you're there and the screensaver and sleep wait while
you play.

### Apps

Playnite gets a Media row with YouTube and NuvioDeck first, then Spotify, Kodi (if you have it) and your own tiles, and a
Utilities row with Audio Lab, Bluetooth, Power, Display, the NuvioDeck patch and updates. YouTube is VacuumTube, YouTube's TV interface for the PC, so it works with the
controller like on a console.

The mouse pointer hides itself after 3 seconds without moving, and the screensaver streams a shared Google Photos album (LB+RB hides a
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

Films go through the PC like everything else, so Audio Lab's Centre slider lifts the dialogue and the equalizer applies;
the upmix stays out of anything that already has its own surround mix. `"passthrough": true` instead sends a film's own
Dolby or DTS track to the soundbar untouched (Kodi and NuvioDeck), which keeps Atmos height effects but leaves dialogue
and volume to the soundbar and the TV remote.

Many soundbars go to standby after a few minutes without sound, even with the TV on. A small helper plays a sound
too quiet to hear so the soundbar stays on, and stops a minute before the PC is due to sleep. Turn it off with
`"keep_soundbar_awake": false`.

Without an Atmos device (or with a TV that only has plain ARC, which can't carry MAT), setup only makes the TV or
receiver the default output and the sound stays normal PCM.

Out of the box the sound favours dialogue: the Clear voices upmix, the Dialogue tone, and films' dialogue lifted 3 dB. For
neutral sound, pick Balanced and Flat in Audio Lab.

Audio Lab (in Media) plays a test sound on each speaker, shows on a map of your speakers what every app is sending, has upmix presets and an
on/off comparison, checks that the upmix reaches the right speakers, and has a lip-sync clip. Its Equalizer tab
(LB/RB switch tabs) has tone presets (Dialogue, Bass boost, Night, Soft treble) and a 10-band equalizer. For anything else Equalizer APO
can do, an administrator can put its commands in `C:\ProgramData\AudioLab\custom.txt`.

### Power

The PC sleeps after 30 minutes without use and wakes with Wake-on-LAN. Up and down in the Power tile change that
(15 minutes to 2 hours, or never), as does Settings > Power; setup only puts back `sleep_minutes` when you change it
in `settings.json`. Windows wouldn't sleep on its own here, since any open audio stream to the TV (the soundbar
keep-alive, Playnite's music) counts as busy, so the keep-alive puts the PC to sleep itself. Like Windows, it waits
while a program asks to stay awake (a film playing, a download) and counts the time from when that ends.

### Display

The Display tile turns HDR on or off, sets how bright normal (SDR) pictures look while HDR is on, switches refresh rate
(24 Hz for films) and resolution, and shows a test pattern. A refresh rate or resolution change goes back by itself after
15 seconds unless you keep it, so a mode the TV can't show never leaves you with a blank screen.

## Controls

Buttons are named the Xbox way; on a PlayStation pad A is Cross, B is Circle, X is Square and Y is Triangle.

Setup is tuned for a PS5 DualSense, the author's pad: that's the button layout you get when you pick `playstation`.
Xbox (XInput) pads should work too but are untested. Picking `xbox` skips DS4Windows and HidHide, and everything else
(the keyboard, the Utilities tools, JoyXoff, NuvioDeck) reads the pad through XInput and names the buttons A/B/X/Y. What an
Xbox pad doesn't get is what DS4Windows adds: the PlayStation row below (Mute closes the app, PS switches apps, touchpad
volume), turning itself off after 15 minutes, and the battery badge. A Switch Pro pad gets the PlayStation profile, untested.

| App | Controls |
|---|---|
| Playnite | X starts a tile, A opens its details, Y searches, B goes back. |
| NuvioDeck | Y searches, with the on-screen keyboard below. In the player, X opens audio tracks and Y opens subtitles. |
| YouTube | VacuumTube reads the controller itself, like YouTube on a TV. Mute (Alt+F4) closes it. |
| Kodi | A selects, B goes back. While a video plays, X opens the on-screen menu, where you can change audio and subtitles. |
| Other apps | JoyXoff: left stick moves the pointer, A clicks, B goes back. |
| Everywhere | L3+Start opens the on-screen keyboard with the text already in the box, so you can fix it there: A types, X deletes, Y adds a space, LB/RB move the cursor, LT is Shift (twice for Caps Lock), RT switches to symbols. B puts the text back in the box, Start does and presses Enter, View cancels. Its bottom row also has Tab (fills this box and moves to the next) and Paste. It replaces Windows' touch keyboard, which setup stops from popping up. L3+X opens JoyXoff's keyboard instead, which also works on the sign-in screen. |
| Spotify | Left stick moves the pointer, A clicks, B goes back, X plays or pauses, LB/RB skip tracks, LT/RT change the volume, the right stick scrolls. Y or View opens the on-screen keyboard in Spotify's search box. A card listing these buttons shows when Spotify comes to the front; Start hides it or brings it back. |
| Power | Left and right pick Sleep, Restart, Shut down, Controllers off (turns every Bluetooth pad off) or BIOS (restarts into the BIOS settings); A selects, and Restart, Shut down and BIOS ask for a second press. Up and down change how long the PC waits before sleeping. B closes. |
| Display | Up and down pick a setting, left and right change it, A turns HDR on or off or shows the test pattern, B closes. After a refresh rate or resolution change, A keeps it and B goes back. |
| Bluetooth | Pair, connect and forget devices: X scans for ones in pairing mode, A pairs a new one or connects / disconnects headphones and speakers, Y twice forgets one, B closes. Pads, keyboards and mice connect by themselves once paired. |
| Audio Lab | LB/RB switch tabs, the D-pad picks and changes, A runs or resets, B closes. On the Equalizer tab, left and right pick a band, up and down set it, X and Y change the tone preset. |
| PlayStation pad (DS4Windows) | Mute closes the app in front (Alt+F4), PS switches apps (Alt+Tab), swiping the touchpad left or right changes the volume. The pad turns itself off after 15 minutes without input to save its battery; PS wakes it. Its light flashes red when the battery is down to 20%. Playnite shows each pad's battery in its top-left corner for a few seconds when you come back to it, and keeps it up while a pad is low. |
| Photo screensaver | LB+RB together hides the photo on screen for good. |

## Your own settings

Your answers are saved in `C:\ProgramData\my-console\settings.json`. Any option in `defaults.psd1` can go there too,
for example `"sleep_minutes": 60` or `"spotify": false`.

To keep them in git, make a private repo with `settings.json` and an `assets` folder (`intro.frames`, `bootlogo.png`,
and art in `media\<tile name>\`) and clone it as `private` next to `setup.ps1`. Setup picks it up from there.

Playnite's menu sounds are my-console's own, made by `tools\make-sounds.py`. To use a sound pack instead, such as
one that sounds like another console, put its files in `assets\sounds` or set `"menu_sounds"` to a folder or an
https link to a .zip. Setup looks for files named `navigation` (moving), `activation` (selecting) and
`CloseAdditionalView` (going back), as .wav, .ogg, .mp3 or .flac, so rename a pack's files to match.

More Media tiles go in `C:\ProgramData\my-console\media.json` (or `private\media.json`), in the same format as
`files\playnite\ConsoleMedia\entries.json`. Playnite keeps each tile starting the way the file says, and a tile there
with the same name as a built-in one replaces it. The row is in name order; give a tile `"sort": "03"` to move it to
the front (YouTube is `01` and NuvioDeck `02`). Add `"row": "Utilities"` to put a tile in the Utilities row instead. If the app reads the controller itself, like YouTube's TV interface, add `"pad": true`:
setup then keeps JoyXoff's mouse and keys out of it, so presses don't count twice.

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

- [Playnite](https://github.com/JosefNemec/Playnite) by Josef Nemec, with the [Selene](https://github.com/mattxslv/Selene)
  theme and Selene Core by mattxslv, and Extra Metadata Loader and Tools from darklinkpower's [Playnite extensions](https://github.com/darklinkpower/PlayniteExtensionsCollection)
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

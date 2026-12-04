# Defaults for setup.ps1. Your answers and overrides live in C:\ProgramData\my-console\settings.json
# (setup.cmd asks on the first run; "setup.cmd -Configure" asks again). Any key below can be overridden there.
@{
    # ---- personal (asked on the first run; blank = off / leave as is)
    user            = ''          # account that signs in and uses the controller (default: whoever runs setup)
    console_name    = ''          # Solaris profile name, e.g. "Living Room"
    console_welcome = ''          # Solaris lock-screen greeting, e.g. "Welcome back"
    album_link      = ''          # shared Google Photos album for the screensaver
    screensaver_minutes = 10      # idle minutes before the photo screensaver starts
    intro           = $false      # boot intro (assets\intro.frames, see files/apps/ConsoleIntro.cs)
    boot_logo       = $false      # boot logo (assets\bootlogo.png, HackBGRT; Secure Boot and BitLocker must be off)
    controller      = 'playstation'   # playstation (PS4/PS5/Switch pads, through DS4Windows) or xbox (any XInput pad)
    snapshot        = ''          # optional captured.tgz from tools/capture.ps1: your Playnite library, profiles, sign-ins

    # ---- what to set up
    playnite        = $true
    keyboard        = $true       # on-screen keyboard on L3+View in every app (JoyXoff's stays on L3+X)
    joyxoff         = $true       # mouse and keyboard from the pad in apps (profiles in files\joyxoff)
    joyxoff_version = '3.65.10.1'
    joyxoff_sha256  = 'e43e0efcd63f0b53ce74e4ca2c3bb6dfcd4301b087a1637de7e060a60c923e9a'
    nuviodeck       = $true
    nuviodeck_patch = $true       # PlayStation glyphs + player controller fixes, re-applied after NuvioDeck updates
    spotify         = $true
    youtube         = $true       # YouTube's TV interface (VacuumTube), with its own controller support
    spotify_card    = $true       # Spotify: card listing the buttons, and Y / View open the keyboard in its search box
    remove_edge_game_assist = $true   # it keeps Edge running in the background, so YouTube opens behind Playnite
    sound           = $true       # Dolby Atmos for Home Theater + Equalizer APO stereo upmix + Audio Lab
    stereo_upmix    = $true
    passthrough     = $true       # Kodi and NuvioDeck send Dolby / DTS tracks to the receiver untouched
    keep_soundbar_awake = $true   # an inaudible sound keeps the soundbar out of standby while nothing plays
    rustdesk        = $false      # remote access (asked on the first run)
    ssh_key         = ''          # SSH public key: turns on SSH for its own key-only admin account (asked on the first run)
    ssh_user        = 'sshadmin'
    sleep           = $true
    sleep_minutes   = 30
    display_off_minutes = 0       # 0 = never; Windows stops the photo screensaver when the display turns off
    block_windows_updates = $false  # asked on the first run
    xbox_mode       = $true       # Windows' Xbox mode via ViVeTool (build 26200.8457+)
    autologon       = $true       # sign in automatically with no password, like a console (asked on the first run)
    console_admin   = $true       # the console account is an administrator, so admin prompts work from the couch (asked)
    console_shell   = $true       # boot straight into Playnite fullscreen (Explorer starts behind it)
    horizontal_layout = $true     # Playnite fullscreen always starts in the horizontal layout
    console_desktop = $true       # auto-hide taskbar, black desktop, no icons, trimmed startup apps
    longshot_button_prompts = 4   # Longshot icons: 0 Auto, 2 Xbox, 3 PS4, 4 PS5
    audio_output_match = ''       # pick the TV / soundbar output by name if several qualify
    boot_logo_width = 640
    updates         = $true       # "Update my-console" in Playnite installs new releases of this repo

    # ---- startup items disabled for the user (the Task Manager way; Task Manager > Startup re-enables them).
    # Launchers Playnite starts when needed; add your own in settings.json.
    startup_disable_run        = @('OneDrive', 'Steam', 'EpicGamesLauncher', 'Discord', 'nefarius_HidHide_Updater')
    startup_disable_run_prefix = @('MicrosoftEdgeAutoLaunch_')
    startup_disable_folder     = @('Playnite.lnk', 'DS4Windows.lnk')
    startup_disable_common     = @()
    startup_disable_tasks      = @('OneDrive Startup Task-*')

    # ---- sources (latest GitHub releases unless pinned with a url + sha256)
    repo             = 'krishneel94/my-console'
    playnite_repo    = 'JosefNemec/Playnite'
    ds4windows_repo  = 'schmaldeo/DS4Windows'
    vigembus_repo    = 'nefarius/ViGEmBus'
    hidhide_repo     = 'nefarius/HidHide'
    nuviodeck_repo   = 'kllakm/NuvioDeck'
    vacuumtube_repo  = 'shy1132/VacuumTube'
    rustdesk_repo    = 'rustdesk/rustdesk'
    playnite_addons  = @(
        @{ id = 'Solaris_b6e50d04-24ae-4ecd-bd3a-080367930992'; kind = 'Themes\Fullscreen'; manifest = 'https://raw.githubusercontent.com/And360red/Solaris/main/InstallerManifest.yaml' }
        @{ id = 'ThemeOptions_904cbf3b-573f-48f8-9642-0a09d05c64ef'; kind = 'Extensions'; manifest = 'https://codeberg.org/ashpynov/ThemeOptions/raw/branch/main/ThemeOptions.yaml' }
        @{ id = 'ExtraMetadataLoader_705fdbca-e1fc-4004-b839-1d040b8b4429'; kind = 'Extensions'; manifest = 'https://raw.githubusercontent.com/darklinkpower/PlayniteExtensionsCollection/master/manifests/Generic_ExtraMetadataLoader.yaml' }
        @{ id = 'Extra_Metadata_tools_2e0349ed-6da2-4095-9457-4c9fb544551e'; kind = 'Extensions'; manifest = 'https://raw.githubusercontent.com/darklinkpower/PlayniteExtensionsCollection/master/manifests/Generic_ExtraMetadataTools.yaml' }
    )
    equalizerapo_url    = 'https://sourceforge.net/projects/equalizerapo/files/1.4.2/EqualizerAPO-x64-1.4.2.exe/download'
    equalizerapo_sha256 = '7403be7427bbe1936a40dded082829b6e217fc4f5990fee5cba501f0ae055afa'
    wub_url             = 'https://www.sordum.org/files/downloads.php?st-windows-update-blocker'
    wub_sha256          = 'c209bc42e43e3d654925b943e2baba819a864897f1c33005afc3751305661ee6'
    vivetool_url        = 'https://github.com/thebookisclosed/ViVe/releases/download/v0.3.4/ViVeTool-v0.3.4-IntelAmd.zip'
    vivetool_sha256     = 'cc27f073f3fe5dd2c3d947faf558fd4b2f8e34454f812689b0d65ee8a52e4147'
    xbox_mode_feature_ids = @(59765208, 58989070)
    hackbgrt_url        = 'https://github.com/Metabolix/HackBGRT/releases/download/v2.6.0/HackBGRT-2.6.0.zip'
    hackbgrt_sha256     = '6204911d777ac03e514b90126568ef6faa1d477779b31c536b142dba92f4a2c0'
}

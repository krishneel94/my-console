# Defaults for setup.ps1. Your answers and overrides live in C:\ProgramData\my-console\settings.json
# (setup.cmd asks on the first run; "setup.cmd -Configure" asks again). Any key below can be overridden there.
@{
    # ---- personal (asked on the first run; blank = off / leave as is)
    user            = ''          # account that signs in and uses the controller (default: whoever runs setup)
    console_name    = ''          # Selene profile name, e.g. "Living Room" ("&" works here, not in Selene's keyboard)
    album_link      = ''          # shared Google Photos album for the screensaver
    screensaver_minutes = 10      # idle minutes before the photo screensaver starts
    intro           = $false      # boot intro (assets\intro.frames, see files/apps/ConsoleIntro.cs)
    boot_logo       = $false      # boot logo (assets\bootlogo.png, HackBGRT; Secure Boot and BitLocker must be off)
    controller      = 'playstation'   # playstation (PS4/PS5/Switch pads, through DS4Windows) or xbox (any XInput pad)
    menu_sounds     = ''          # your own menu sounds: a folder or https .zip link (see README); blank = my-console's
    snapshot        = ''          # optional captured.tgz from tools/capture.ps1: your Playnite library, profiles, sign-ins

    # ---- what to set up
    playnite        = $true
    keyboard        = $true       # on-screen keyboard on L3+Start (L3+Options on a PlayStation pad) in every app (JoyXoff's stays on L3+X)
    joyxoff         = $true       # mouse and keyboard from the pad in apps (profiles in files\joyxoff)
    gamecube_adapter = $true      # official GameCube controller adapter, when one is plugged in: WinUSB driver so Dolphin and games that support it see its 4 ports
    joyxoff_version = '3.65.10.1'
    joyxoff_sha256  = 'e43e0efcd63f0b53ce74e4ca2c3bb6dfcd4301b087a1637de7e060a60c923e9a'
    nuviodeck       = $true
    nuviodeck_patch = $true       # PlayStation glyphs + player controller fixes, re-applied after NuvioDeck updates
    codeine_patch   = $true       # NuvioCodeineXO, if you install it: Square/Triangle open audio/subtitles in the player, PS glyphs
    ds4windows_patch = $true      # DS4Windows looks for a newly connected PlayStation pad after 0.15 s, not 2 s (files\ds4windows\quick-detect.patch)
    spotify         = $true
    voice_typing    = $true       # Parakeet: offline speech to text for the on-screen keyboard's voice key (R3)
    youtube         = $true       # YouTube's TV interface (VacuumTube), with its own controller support
    spotify_card    = $true       # Spotify: card listing the buttons, and Y / View open the keyboard in its search box
    voice_commands  = $false      # "hey console, pause" / "open <tile>" / "what can I say" (files\apps\commands.txt) on the pad's mic (always listening, offline with Vosk, nothing is saved or sent)
    live_sports     = $false      # live sports in Nuvio: hosts the Nuvio Live Sports addon on this PC (see README)
    local_llm       = $false      # a private AI chat page on this PC's graphics card, for your laptop and phone (see README; the model is uncensored)
    local_llm_webui = $false      # with local_llm: Open WebUI on port 3000, with file tools the AI can use (see README)
    firefox         = $true       # Firefox ESR is the Browser tile (open source; Edge stays for tiles that ask for it)
    ublock          = $true       # uBlock Origin in Firefox, uBlock Origin Lite in Edge
    video_links     = $true       # video file links in the Browser (.mkv/.mp4, Pixeldrain) play full screen in mpv (needs firefox)
    remove_edge_game_assist = $true   # it keeps Edge running in the background, so YouTube opens behind Playnite
    sound           = $true       # Dolby Atmos for Home Theater + Equalizer APO stereo upmix + Audio Lab
    stereo_upmix    = $true
    passthrough     = $false      # films go through the PC (Audio Lab lifts the dialogue); $true sends Kodi's and NuvioDeck's
                                  # own Dolby / DTS track to the soundbar instead, keeping Atmos height effects
    keep_soundbar_awake = $false  # an inaudible sound keeps the soundbar out of standby, for bars whose auto power-off can't be turned off
    spatial_auto    = $false      # after Windows re-creates the TV's output, the sound watcher re-picks Dolby Atmos in Settings itself (Settings shows for a few seconds)
    rustdesk        = $false      # remote access (asked on the first run)
    game_streaming  = $false      # Sunshine: play on a laptop or phone with Moonlight (asked on the first run)
    tailscale       = $false      # with game_streaming: Tailscale, so Moonlight works away from home (asked)
    ssh_key         = ''          # SSH public key: turns on SSH for its own key-only admin account (asked on the first run)
    ssh_user        = 'sshadmin'
    sleep           = $true
    sleep_minutes   = 30
    display_off_minutes = 0       # 0 = never; Windows stops the photo screensaver when the display turns off
    smartscreen     = $true       # $false: no "Windows protected your PC" screen before unsigned downloads run (Defender still scans them)
    tv_mac          = ''          # the TV's MAC address: the PC turns the TV on when it starts or wakes (see README)
    block_windows_updates = $false  # asked on the first run
    xbox_mode       = $true       # Windows' Xbox mode via ViVeTool (build 26200.8457+)
    autologon       = $true       # sign in automatically with no password, like a console (asked on the first run)
    console_admin   = $true       # the console account is an administrator, so admin prompts work from the couch (asked)
    console_shell   = $true       # boot straight into Playnite fullscreen (Explorer starts behind it)
    horizontal_layout = $true     # Playnite fullscreen always starts in the horizontal layout
    console_desktop = $true       # auto-hide taskbar, black desktop, no icons, trimmed startup apps, no device plug-in sounds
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

    # ---- sources. Every download is pinned to a release tested on the author's PC, with the sha256 of the file.
    #      Not pinned: the .NET runtime and Spotify (signed by Microsoft / Spotify) and Dolby Access (Microsoft Store).
    repo             = 'krishneel94/my-console'
    release_key      = 'ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIKiyqe7k7WddRnYEycaPNECbR87U3djiX6qjPXwUL510'   # release zips are signed with it (tools/release.sh)
    playnite_repo    = 'JosefNemec/Playnite'
    ds4windows_repo  = 'hbashton/DS4Windows'   # DS4Windows 5 with VIIPER (release candidates: keep it pinned)
    hidhide_repo     = 'nefarius/HidHide'
    nuviodeck_repo   = 'kllakm/NuvioDeck'
    vacuumtube_repo  = 'shy1132/VacuumTube'
    rustdesk_repo    = 'rustdesk/rustdesk'
    sunshine_repo    = 'LizardByte/Sunshine'
    mpv_repo         = 'shinchiro/mpv-winbuild-cmake'
    # GitHub release tag and sha256 of the file setup installs. A repo not listed (e.g. your own fork) gets its latest release.
    pinned = @{
        'JosefNemec/Playnite'  = '10.65', '99959aabf2feae11c71b8a4dbd4286f01071ed2a865b02f3c069974acf8244f1'
        'hbashton/DS4Windows'  = 'VIIPERRC4.6.7', 'b0b451c6497a34f1300792ae493f83d2b06229da6e4e53dd2bf163ccbf8c896c'
        'mtkennerly/ludusavi'  = 'v0.31.0', 'f47a8ad8c708f01d2eb124704973beffab205e292f5287a10fc4a101f8d68706'
        'nefarius/HidHide'     = 'v1.5.230.0', 'f4bbbcb82e6258641b887c74bc81c4c5f66e4aa811808dfc304347687b7605f6'
        'kllakm/NuvioDeck'     = 'v0.1.38', '70d4aff1ac6189efd2fc38144dc5dceb4a042d6cccf42af28e9de87b4a4b9137'
        'shy1132/VacuumTube'   = 'v2.1.1', 'bb9299b7712a2d1d32c02e1165e3a6776cfa2e80dfa05e098049892decac7b1d'
        'shinchiro/mpv-winbuild-cmake' = '20261208', 'fec0497e6baadcfbda036a3934d40de9b9d1647371e71227102d218ebd3f7c41'
        'rustdesk/rustdesk'    = '1.4.9', 'eaedeb0088e687bf46f7c46a9c6ea5493ce51f3134dfd6acbedb47b5b9136274'
        'LizardByte/Sunshine'  = 'v2026.914.233613', '1d7fed8beecd5889dc7ff14cf9f42d6d38f37c3066c13c6c2a5f4e91847e0ccf'
    }
    playnite_addons  = @(   # Selene 1.5.8 (theme + Selene Core), Extra Metadata Loader 1.87, Extra Metadata Tools 2.17
        @{ id = 'Selene_a98e0027-fa6a-4f5e-a087-bad8d69f2443'; kind = 'Themes\Fullscreen'; sha256 = '8398d05e02565ca947b0acb8aebacbb37fc2294566ebcb3479c586e207fd7c23'
           url = 'https://github.com/mattxslv/Selene/releases/download/v1.5.8/Selene.pthm' }
        @{ id = 'SeleneCore_cd424c29-97f4-4dd0-aa66-4d8e01cc8724'; kind = 'Extensions'; sha256 = 'f453455130625fa02171cb9d70e5d2aa5ff34e187b6ad0601f4949a17bd8ecdd'
           url = 'https://github.com/mattxslv/Selene/releases/download/v1.5.8/SeleneCore.pext' }
        @{ id = 'ExtraMetadataLoader_705fdbca-e1fc-4004-b839-1d040b8b4429'; kind = 'Extensions'; sha256 = '7ff1f0bbabd3d7fd240f886b094b053a8df2135278076b80c922b48bffa6616e'
           url = 'https://github.com/darklinkpower/PlayniteExtensionsCollection/releases/download/2026.04.11_afc951aa/ExtraMetadataLoader_705fdbca-e1fc-4004-b839-1d040b8b4429_1_87.pext' }
        @{ id = 'Extra_Metadata_tools_2e0349ed-6da2-4095-9457-4c9fb544551e'; kind = 'Extensions'; sha256 = 'c65848287873e15ae84fa1afda74b1cb8eb67d27cd467dda282f053d030091bc'
           url = 'https://github.com/darklinkpower/PlayniteExtensionsCollection/releases/download/2024.05.12_b43337e1/Extra_Metadata_tools_2e0349ed-6da2-4095-9457-4c9fb544551e_2_17.pext' }
        # store libraries (Playnite 10 doesn't ship them); Xbox needs a desktop-mode sign-in, so it's left to Selene
        @{ id = 'SteamLibrary_Builtin'; kind = 'Extensions'; sha256 = 'eda478c737d2299b94f072eeb6314a620f2ed9cff9a99298041527e106122329'
           url = 'https://playnite.link/download/extensions/bins/SteamLibrary_Builtin_2_52.pext' }
        @{ id = 'EpicGamesLibrary_Builtin'; kind = 'Extensions'; sha256 = '57b1c4b568f4a7573218bbb73e9eadb3dddcc4e82bd519a273746106f2194da5'
           url = 'https://playnite.link/download/extensions/bins/EpicGamesLibrary_Builtin_2_35.pext' }
        @{ id = 'GogLibrary_Builtin'; kind = 'Extensions'; sha256 = 'c9d2351cdfb8893ac115b4e8edf8fd588ecc592d494f830ebf859fa313f5262d'
           url = 'https://playnite.link/download/extensions/bins/GogLibrary_Builtin_2_26.pext' }
        # save backups when a game closes (program: mtkennerly/ludusavi below); one tile per game in two stores
        @{ id = 'mtkennerly.ludusavi'; kind = 'Extensions'; sha256 = '16d727535096aedb2d7fa2102ea065aa7141f12e7d124852d1d1532337ea583e'
           url = 'https://github.com/mtkennerly/ludusavi-playnite/releases/download/v0.18.2/ludusavi-playnite-v0.18.2.pext' }
        @{ id = 'felixkmh_DuplicateHider_Plugin'; kind = 'Extensions'; sha256 = 'f2409b10f88087545c92db2280b7a28720d992e0abaa1e62317f11ba7bd1e107'
           url = 'https://github.com/felixkmh/DuplicateHider/releases/download/v3.14.5/felixkmh_DuplicateHider_Plugin_3_14_5.pext' }
    )
    equalizerapo_url    = 'https://sourceforge.net/projects/equalizerapo/files/1.4.2/EqualizerAPO-x64-1.4.2.exe/download'
    equalizerapo_sha256 = '7403be7427bbe1936a40dded082829b6e217fc4f5990fee5cba501f0ae055afa'
    wub_url             = 'https://www.sordum.org/files/downloads.php?st-windows-update-blocker'
    wub_sha256          = 'c209bc42e43e3d654925b943e2baba819a864897f1c33005afc3751305661ee6'
    vivetool_url        = 'https://github.com/thebookisclosed/ViVe/releases/download/v0.3.4/ViVeTool-v0.3.4-IntelAmd.zip'
    vivetool_sha256     = 'cc27f073f3fe5dd2c3d947faf558fd4b2f8e34454f812689b0d65ee8a52e4147'
    xbox_mode_feature_ids = @(59765208, 58989070)
    hackbgrt_url        = 'https://github.com/Metabolix/HackBGRT/releases/download/v2.6.0/HackBGRT-2.6.0.zip'
    vigembus_url        = 'https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe'
    vigembus_sha256     = '89220a7865076b342892f98865f3499fb7c4cfd673159e89d352c360fd014c6a'
    tailscale_url       = 'https://pkgs.tailscale.com/stable/tailscale-setup-1.106.6-amd64.msi'
    tailscale_sha256    = '9b7bef47bc3b6eb717118fc591413321eb0737c59b801c5347ec71dd25cab38b'
    live_sports_url     = 'https://codeload.github.com/rajhodedara/live-sport-plugin/tar.gz/61d8207352a9ac1335e8f468c5760c198c766ac8'
    live_sports_sha256  = '34b049015959e4e72202a66febfc4478c5e21544d832dc819bd25e1919c0defa'
    llamacpp_url        = 'https://github.com/ggml-org/llama.cpp/releases/download/b13876/llama-b13876-bin-win-vulkan-x64.zip'
    llamacpp_sha256     = '227f3851200b9dd7a9e9e1be385020ffbcb04a3307a6787c0f1ff24924fa4a86'
    llama_swap_url      = 'https://github.com/mostlygeek/llama-swap/releases/download/v287/llama-swap_287_windows_amd64.zip'
    llama_swap_sha256   = 'f1ce350c8848e7d88c9437b1e6c5fda0d9d0d71e989ed36254a4b99058ba14b5'
    local_llm_model_url    = 'https://huggingface.co/mradermacher/Huihui-Qwopus3.5-9B-v3-abliterated-i1-GGUF/resolve/main/Huihui-Qwopus3.5-9B-v3-abliterated.i1-Q4_K_M.gguf'
    local_llm_model_sha256 = 'c5ff2fb6fef01ed7d9d7b9cc1ac31ab81bfbafa6aedda496873bdaee5186ddb4'
    local_llm_yield_to     = @('mpv', 'NuvioDeck', 'NuvioCodeineXO', 'VacuumTube', 'kodi')   # the AI stops while these run (games from Playnite too)
    local_llm_fs_roots     = @('C:\ProgramData\my-console')   # folders the web page's file tools may use; %USERPROFILE%\Downloads and *:\Games (every drive) work too
    local_llm_python       = '3.11.18'
    uv_url              = 'https://github.com/astral-sh/uv/releases/download/0.14.0/uv-x86_64-pc-windows-msvc.zip'
    uv_sha256           = '4599e5fcab7f4eb1c1524c2ead0a95f825971b5d32015cdc22477193b4b7e27f'
    node_url            = 'https://nodejs.org/dist/v26.15.1/node-v26.15.1-win-x64.zip'
    node_sha256         = 'd2547f11d5f9b9d227c73ae32ce7c47ea9acfdf1fe77421268909c5e0c37de1e'
    hackbgrt_sha256     = '6204911d777ac03e514b90126568ef6faa1d477779b31c536b142dba92f4a2c0'
    vosk_url            = 'https://github.com/alphacep/vosk-api/releases/download/v0.3.45/vosk-win64-0.3.45.zip'
    vosk_sha256         = 'f1dcc9cca460630f81ea8f71794f69c80bed6556d2a4e6237b5785e1d2dff34b'
    vosk_model_url      = 'https://alphacephei.com/vosk/models/vosk-model-small-en-us-0.15.zip'
    vosk_model_sha256   = '30f26242c4eb449f948e42cb302dd7a686cb29a3423a8367f99ff41780942498'
    sherpa_url          = 'https://github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.4/sherpa-onnx-v2.0.4-win-x64-shared-MT-Release-no-tts.tar.bz2'
    sherpa_sha256       = '156c0bc9d11c2e487988af145b1884e52b407930e4fbe5f0ff16fb65c7a639a8'
    parakeet_url        = 'https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v2-int8.tar.bz2'
    parakeet_sha256     = '32138e576b4f074155bb3c51f3a7c242c741948b5fce2c6e670cfbf43ccd4775'
}

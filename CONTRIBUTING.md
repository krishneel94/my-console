# Contributing

Bug reports and pull requests are welcome. Attach the log from `C:\ProgramData\my-console\logs` to bug reports.

## Layout

- `setup.ps1` runs the steps in `steps\` in order; `defaults.psd1` holds every setting and pinned download.
- `files\` holds what the steps install: helper apps (C#, built on the PC with the .NET Framework compiler),
  Playnite extensions, JoyXoff profiles as text, and the NuvioDeck patch.
- `setup.cmd -Only sound` runs only the steps whose names match, which is handy while testing one part.

## JoyXoff profiles

Profiles live as text in `files\joyxoff`. After changing one in JoyXoff's window, run `tools\joyxoff-export.ps1` in
an admin PowerShell to write it back.

## Releases

Bump `VERSION` in a PR. Once it's on main, run `GITHUB_TOKEN=... tools/release.sh` from Linux or WSL. It tags main;
the Release workflow builds the zip (with the NuvioDeck DLLs, from `tools/build-dlls.sh`) and an attestation, and
leaves a draft. The script checks the zip matches the tag, signs it with the maintainer's release key and publishes it
as a pre-release. Installs and updates refuse a zip without a valid signature.

`tools/build-nuviodeck-ps.sh [hintbar|hdrtitle|focus]` rebuilds the NuvioDeck class patches with Kotlin and a JDK from
Adoptium when a NuvioDeck release changes the files they replace.

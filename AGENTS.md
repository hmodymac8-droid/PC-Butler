# Working on PC Butler

Read `HANDOVER.md` for the full background. This file holds the rules that apply to every change.

## One program, two desktop versions

PC Butler ships for **Windows** (`src/PCButler`, WPF) and **Linux** (`src/PCButler.Linux`, Avalonia),
plus the phone app (`src/PCButler.Android`). Both desktop versions share one engine:
`PCButler.Linux.csproj` compiles the source of `PCButler.Core`, `.Core.Files`, `.Core.Portal` and
`.Core.Search` straight in. So a change to those folders changes **both** versions.

For every feature or fix, decide which versions it concerns and do the work for each of them:

- **Shared engine code** (the four folders above): keep it building for both. Windows-only code goes
  behind `#if WINDOWS` with a Linux counterpart under `#if !WINDOWS` (see `RecycleBin.Linux.cs`,
  `Shell.Open`/`Reveal`, the Cleaner's Linux categories). Never call a Windows API (registry, P/Invoke
  into Windows DLLs, WPF, WinForms) from code the Linux app compiles.
- **A new or changed page or tool** on Windows: make the same change in `src/PCButler.Linux/Pages`
  when the Linux version has that tool. Its tools are Search, Sorter, Duplicates, Storage, Cleaner,
  Shredder, Internet, Scan LAN, Courier, Clipboard history, Vault, History, Settings and About.
- **A new tool**: add it to the Linux version too, unless it cannot work there (it needs the registry,
  Windows services, the MFT, Explorer and so on). Booster, Benchmark, Programs, Photo Finder, the FPS
  overlay and the Explorer menu are Windows-only for that reason.
- **Windows-only on purpose**: say so in the changelog entry ("Windows only: ...").
- **A Linux bug**: check whether Windows has the same bug in the shared code, and the other way round.
- **Courier, the vault and settings files** must stay compatible between Windows, Linux and the phone.
  A vault or a Courier transfer made on one must open on the others.
- Texts shown to the user are in English and Arabic (`src/PCButler.Core/Translations/ar.json`), on both
  versions. Paths and folders: use `Path.Combine` and the XDG folders on Linux, never hard-coded `\`.

## Before calling a change done

1. Build both desktop versions:
   - Linux: `dotnet build src/PCButler.Linux`
   - Windows: `dotnet build src/PCButler` (on Linux add `-p:EnableWindowsTargeting=true`; that checks it
     compiles, but only Windows can run it)
   - Tests: `dotnet run --project tests/PCButler.Tests`
2. **Version:** bump `AppInfo.Version` in `src/PCButler.Core/AppInfo.cs` and `<Version>` in
   `src/PCButler/PCButler.csproj` together, and add the entry to both `CHANGELOG.md` and `CHANGELOG.ar.md`.
3. **Linux packages, always kept current:** after any version bump, run `./build-linux.sh` (needs Linux,
   the .NET 10 SDK and `dpkg-deb`). Commit the new `dist/linux/pcbutler_<version>_amd64.deb` and
   `dist/linux/PCButler-linux-x64.tar.gz` in the same pull request, and delete the old `.deb`.
   Only one `.deb` stays in `dist/linux`. The "Linux packages" check fails when the `.deb` version and
   `AppInfo.Version` differ.
4. **Android APK:** a change to the phone app rebuilds `dist/android/PCButler.apk` in the same pull request
   (see `HANDOVER.md`).

## Releasing

A desktop release (`vX.Y.Z`, equal to `AppInfo.Version`) carries all three files:
`PCButlerSetup.exe` (made on Windows by `./build.ps1`), the `.deb` and the `.tar.gz`. The Windows
updater takes the latest release and looks for an asset ending in `setup.exe`. Never publish a
desktop release without the installer: if it cannot be built yet, leave the release as a draft.

## House rules

- Commits, pull requests and published files do not mention AI tools.
- Git identity: `hmodymac8-droid` with `hmodymac8-droid@users.noreply.github.com`.
- The project is proprietary (see `LICENSE`); new source files start with the same SPDX and copyright
  header as the existing ones.
- Do not commit tool leftovers (`.playwright-mcp/`, screenshots made while testing, `bin/`, `obj/`).

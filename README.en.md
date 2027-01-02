# Luma-ToolKit

<p align="center">
  <img src="src/LumaToolKit/Assets/luma-256.png" alt="Luma-ToolKit logo" width="128" height="128">
</p>

### 5.0.1 · Full

- Converter cards show file sizes, output formats and progress. Conversion controls stay visible while scrolling.
- Fixed MSI detection and added APPINSTALLER, APPX, APPXBUNDLE, MSIX and MSIXBUNDLE recognition in the file picker, catalog, scanner and USB diagnostics.
- The scanner recognizes Programs/Other and can import automatically discovered apps without duplicate cards. Choose the primary file manually for ambiguous matches.

### 5.0.0 · Luma Converter

Tools → Converter. Full downloads required modules on demand. Offline includes the converter engines. Keep Modules beside the launcher. See CONVERTER.md. [Luma Converter](docs/CONVERTER.md)

## Portable Launcher & Install Manager

English · [Русский](README.md)

Luma-ToolKit is a portable Windows 10/11 x64 launcher and installation manager built with C# / .NET 10 / WPF. Organize a USB or Ventoy library, discover programs, manage profiles and launch or install selected applications. It ships as a self-contained executable and portable ZIP; no third-party installers are included.

[Latest release](https://github.com/JohnBirlich/Luma-ToolKit/releases/latest) · [Documentation](docs/) · [Issues](https://github.com/JohnBirlich/Luma-ToolKit/issues)

## Highlights

**Since 3.7.0:** adaptive live system dashboard, optional hardware sensors, expanded Tweaker, more precise installer matching and version selection, responsive grids and bilingual interface. [Release notes](docs/RELEASE_NOTES_v3.7.0.md).

## Version 4.1.0

Nine dashboard themes, grouped navigation and a drive selector beside Programs in USB details. Switching libraries requires an empty queue and does not move files.

[4.1.0](docs/RELEASE_NOTES_v4.1.0.md)

## Version 4.0.0

- Updates. Startup checks are optional. Review the version, SHA-256 and signature. A hash checks integrity only. Confirm to close LTK, then reopen it manually. Use the restore button to roll back. If LTK cannot start, close it and compare Data/Backups/ltk-previous.exe with Old in Data/Cache/ltk-swap.json and a trusted checksum for the previous release. Keep a separate copy of the current executable. Restore only Luma-ToolKit.exe and retain JSON files and Data.
- Installed apps. Search by name or publisher. Review uncertain matches and edit links to catalog entries. Adding an installer to the queue does not run it.
- Queue. Reconnect the original drive and restore the queue manually. Review the installer version and check interrupted installations before starting. Optional partial downloads require SHA-256, byte ranges and a strong ETag.
- Overview. Select an adapter and history period. A dash means no reading. With PawnIO installed, the separate sensor reader requests UAC once per session. Standard counters remain available if declined.
- Tweaker profiles. Choose settings, save a profile or export JSON. Opening and importing profiles do not query Windows settings. Choose Apply selected and confirm the listed changes. Restoration requires a local snapshot.
- USB maintenance. Start SHA-256 comparison manually in USB diagnostics. The cleanup preview retains all files. Review paths and names before sharing HTML, CSV or JSON reports.

If a swap leaves the EXE missing, obtain a trusted SHA-256 for the original EXE. Verify Data/Cache/ltk-apply.exe against that digest before running it. Run the following in PowerShell from PortableLauncher, replacing HASH with the verified value. Recovery only restores an absent executable. If the hash or volume changed, restore a known-good copy manually.

    Start-Process .\Data\Cache\ltk-apply.exe -ArgumentList '--ltk-recover','HASH' -Wait -PassThru

[4.0.0](docs/RELEASE_NOTES_v4.0.0.md)


- Catalog with categories, search, filters, profiles and automatic discovery of existing program folders.
- Source management, confirmed downloads, sequential installation queue and operation history.
- Read-only USB detection and explicit structure creation/repair on the selected root.
- Scoped executable resolution, asynchronous catalog loading and deferred version/icon metadata.
- USB diagnostics: quick inventory, optional SHA-256 comparison, manual matching, search and issues-only filtering.
- Windows Tweaker with reversible changes, seven read-only diagnostic scripts, Visual C++ runtimes, logs, backups and theming.
- Real-time hardware dashboard with Windows CPU utility counters, adapter-specific GPU data, RAM, storage and network metrics; optional separately installed PawnIO support and explicit unavailable readings.
- Application and sidebar branding, consistent icon refresh across themes, responsive card grids, and Russian/English localization.
- Missing installers and manual selection are distinct states; an Office update-only package is not a full installer. 3DMark 11 and Cinebench are no longer stock entries; existing files are preserved.

## Start and update

Download the portable ZIP from Releases, extract it to your storage root, and launch `PortableLauncher/Luma-ToolKit.exe`. To update an existing copy, close the launcher, back up your configs and Data, and replace the executable and documentation without overwriting user-authored JSON or Programs. The executable is self-contained.

```text
USB/
├── PortableLauncher/
│   ├── Luma-ToolKit.exe
│   ├── apps.json
│   ├── profiles.json
│   ├── sources.json
│   ├── README.txt
│   ├── README.en.txt
│   ├── LICENSE
│   └── Data/
├── Programs/Category/Application/Installer/
├── Runtimes/
└── Scripts/
```

Use only the required Installer, Portable or Package variants; some portable programs may use an app root. Profiles are logical, not physical folders. Existing user files and original versioned filenames are preserved. The launcher creates its own Data directories as needed; generating the program hierarchy is an explicit action.

## USB diagnostics (3.6.3)

Open **USB diagnostics** in the sidebar. Inspect literal and resolved paths, missing files, matching candidates, empty app/variant folders and same-name folders. Search by application or path and enable the issues-only filter. Optional cancellable SHA-256 comparison checks nonempty files with matching sizes; identical bytes do not imply interchangeable applications. LDPlayer 9 and 14 retain distinct version identities; a card with multiple eligible installers opens a compact version picker. Internal resource folders are excluded from empty-app reporting.

A missing registered primary file can be manually bound to a scoped candidate after explicit confirmation. The launcher revalidates the file, scope and storage identity before saving. Previous arguments, working directory and silent flags are reset. No diagnostic operation launches, renames, moves or deletes files. Hash-pinned and discovered-only cards use the regular catalog editor for deliberate edits. See [USB diagnostics](docs/USB_DIAGNOSTICS.md).

## Security and storage

Existing local files are not required to pass a SHA-256 or Authenticode check before launch; manual verification is available. Downloads retain HTTPS, expected-hash, signature and publisher checks as applicable and require user confirmation. Unknown trust or revocation status is not proof of safety. Catalog deletion does not delete program files. Windows Tweaker changes system settings only after explicit user action.

Settings, logs, backups and cache are stored alongside the executable in Data. Download release checksums from GitHub and compare the SHA-256 of your EXE or ZIP with SHA256SUMS.txt.

## Build and test

On Windows with the .NET 10 SDK and PowerShell:

```powershell
dotnet restore LumaToolKit.sln
dotnet build LumaToolKit.sln -c Release
dotnet test tests/LumaToolKit.Tests/LumaToolKit.Tests.csproj -c Release
.\scripts\publish.ps1
```

GitHub Actions runs Windows Release build, xUnit, configuration parity, fallback Tweaker tests, exact executable icon-resource verification, WPF startup smoke and packaging with SHA-256. CI startup does not substitute for physical USB or visual UI testing.

## Documentation and license

- [Release notes v3.7.1](docs/RELEASE_NOTES_v3.7.1.md)
- [Release notes v3.7.0](docs/RELEASE_NOTES_v3.7.0.md)
- [Release notes v3.6.4](docs/RELEASE_NOTES_v3.6.4.md)
- [Release notes v3.6.3](docs/RELEASE_NOTES_v3.6.3.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Adding custom apps](docs/ADD_CUSTOM_APPS.md)
- [Manual test checklist](docs/MANUAL_TEST_CHECKLIST.md)
- [GPL-3.0 license](LICENSE)

### PawnIO on a new computer

When the driver is missing, Dashboard shows Install PawnIO. Click and confirm: LTK uses the official signed 2.2.0 installer beside the EXE (including offline), downloads it from GitHub if absent, or lets you select the file yourself. Size, SHA-256 and Authenticode signature are checked before running setup. Keep the official signed edition and approve UAC if intended. LTK itself stays unelevated. The driver installs into Windows on that PC, not on the USB drive; standard Windows counters remain available if declined. Restart Windows manually if requested. Official site: https://pawnio.eu/

Luma-ToolKit v5.0.0 — Portable Launcher & Install Manager
========================================================
Windows 10/11 x64 | .NET 10 self-contained | Ventoy-compatible USB layout

Tools → Converter. Full downloads required modules on demand. Offline includes the converter engines. Keep Modules beside the launcher. See CONVERTER.md.

GETTING STARTED
Extract the portable ZIP to your chosen storage root. Run
PortableLauncher/Luma-ToolKit.exe. No separate .NET runtime is required.
Keep apps.json, profiles.json, sources.json and Data beside the launcher.
For an existing installation, close LTK and back up those files. Replace
the EXE and documentation, not your personal configuration or Programs.

PROGRAM LIBRARY
Use Programs/<Category>/<Application>/<Installer|Portable|Package>/.
Only create variants you need. Basic and Advanced are logical profiles,
not disk folders. Existing files are never automatically moved or deleted.
USB detection is read-only; create/repair folders explicitly on the
selected storage root. Keep original vendor and versioned filenames.

USB DIAGNOSTICS (new in 3.6.3)
Open "USB diagnostics" in the sidebar. The quick scan lists configured
and resolved paths, missing entries, scoped candidates, empty app/variant
folders and same-name folders. Search by program or path, or select
"Issues only". Select a row to compare both paths.
Use "Compare content (SHA-256)" for an optional, cancellable comparison
of nonempty same-size files. Matching bytes do not prove app identity:
LDPlayer 9 and 14 retain distinct version identities. If multiple eligible
installers are present, choose the desired version in the install dialog.
Internal resource folders are not treated as missing applications.
For a missing registered primary file, choose a candidate from the same
application and variant, then explicitly confirm the config-only change.
Old launch arguments, working directory and silent flags are reset.
No file is launched, renamed, moved or deleted by diagnostics.

APP ICONS (3.6.4)
Icons load in the background from suitable EXE and MSI resources.
A default placeholder is shown when no product icon is available.
Reading icons does not run or install applications. The Luma application
icon is verified against all nine source ICO frames before deployment.
Theme changes retain product icons. Missing files, manual selection and
update-only packages are distinct states. 3DMark 11 and Cinebench are no
longer bundled catalog entries; existing files are preserved.

SECURITY
Existing local files are not subjected to mandatory hash/signature checks;
manual verification is available. You decide whether to trust local files.
New downloads retain HTTPS, expected hash and Authenticode/publisher
checks when applicable and require confirmation. Third-party installers
are not included. Untrusted files are not automatically launched.
Removing a catalog entry does not delete program files.
Use Windows Tweaker only for explicitly selected system changes.

SUPPORT
Project: https://github.com/JohnBirlich/Luma-ToolKit
Releases: https://github.com/JohnBirlich/Luma-ToolKit/releases/latest
Issues: https://github.com/JohnBirlich/Luma-ToolKit/issues
Language: README.txt (Russian) | README.en.txt (English)
License: GPL-3.0 (see LICENSE)

SYSTEM DASHBOARD (3.7.0)
Live CPU, RAM, network and volume metrics. Optional temperatures and power require the separately installed official signed PawnIO driver (https://pawnio.eu/). The launcher remains unelevated; sensor access may request UAC once per session. Unsupported readings are shown as unavailable. See THIRD_PARTY_NOTICES.txt.

Version 4.1.0

Nine dashboard themes, grouped navigation and a drive selector beside Programs in USB details. Switching libraries requires an empty queue and does not move files.

Version 4.0.0

• Updates. Startup checks are optional. Review the version, SHA-256 and signature. A hash checks integrity only. Confirm to close LTK, then reopen it manually. Use the restore button to roll back. If LTK cannot start, close it and compare Data/Backups/ltk-previous.exe with Old in Data/Cache/ltk-swap.json and a trusted checksum for the previous release. Keep a separate copy of the current executable. Restore only Luma-ToolKit.exe and retain JSON files and Data.
• Installed apps. Search by name or publisher. Review uncertain matches and edit links to catalog entries. Adding an installer to the queue does not run it.
• Queue. Reconnect the original drive and restore the queue manually. Review the installer version and check interrupted installations before starting. Optional partial downloads require SHA-256, byte ranges and a strong ETag.
• Overview. Select an adapter and history period. A dash means no reading. With PawnIO installed, the separate sensor reader requests UAC once per session. Standard counters remain available if declined.
• Tweaker profiles. Choose settings, save a profile or export JSON. Opening and importing profiles do not query Windows settings. Choose Apply selected and confirm the listed changes. Restoration requires a local snapshot.
• USB maintenance. Start SHA-256 comparison manually in USB diagnostics. The cleanup preview retains all files. Review paths and names before sharing HTML, CSV or JSON reports.

If a swap leaves the EXE missing, obtain a trusted SHA-256 for the original EXE. Verify Data/Cache/ltk-apply.exe against that digest before running it. Run the following in PowerShell from PortableLauncher, replacing HASH with the verified value. Recovery only restores an absent executable. If the hash or volume changed, restore a known-good copy manually.

    Start-Process .\Data\Cache\ltk-apply.exe -ArgumentList '--ltk-recover','HASH' -Wait -PassThru

### PawnIO on a new computer

When the driver is missing, Dashboard shows Install PawnIO. Click and confirm: LTK uses the official signed 2.2.0 installer beside the EXE (including offline), downloads it from GitHub if absent, or lets you select the file yourself. Size, SHA-256 and Authenticode signature are checked before running setup. Keep the official signed edition and approve UAC if intended. LTK itself stays unelevated. The driver installs into Windows on that PC, not on the USB drive; standard Windows counters remain available if declined. Restart Windows manually if requested. Official site: https://pawnio.eu/

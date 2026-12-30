Luma-ToolKit v3.7.0 — Portable Launcher & Install Manager
========================================================
Windows 10/11 x64 | .NET 10 self-contained | Ventoy-compatible USB layout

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
Open "Диагностика USB" in the sidebar. The quick scan lists configured
and resolved paths, missing entries, scoped candidates, empty app/variant
folders and same-name folders. Search by program or path, or select
"Только проблемы" (issues only). Select a row to compare both paths.
Use "Сравнить содержимое (SHA-256)" for an optional, cancellable comparison
of nonempty same-size files. Matching bytes do not prove app identity:
LDPlayer 9 and 14 remain separate entries. Internal resource folders
are not treated as missing applications.
For a missing registered primary file, choose a candidate from the same
application and variant, then explicitly confirm the config-only change.
Old launch arguments, working directory and silent flags are reset.
No file is launched, renamed, moved or deleted by diagnostics.

APP ICONS (3.6.4)
Icons load in the background from suitable EXE and MSI resources.
A default placeholder is shown when no product icon is available.
Reading icons does not run or install applications.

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

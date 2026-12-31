# Luma-ToolKit 4.0.0

Version 4.0.0

- Updates. Startup checks are optional. Review the version, SHA-256 and signature. A hash checks integrity only. Confirm to close LTK, then reopen it manually. Use the restore button to roll back. If LTK cannot start, close it and compare Data/Backups/ltk-previous.exe with Old in Data/Cache/ltk-swap.json and a trusted checksum for the previous release. Keep a separate copy of the current executable. Restore only Luma-ToolKit.exe and retain JSON files and Data.
- Installed apps. Search by name or publisher. Review uncertain matches and edit links to catalog entries. Adding an installer to the queue does not run it.
- Queue. Reconnect the original drive and restore the queue manually. Review the installer version and check interrupted installations before starting. Optional partial downloads require SHA-256, byte ranges and a strong ETag.
- Overview. Select an adapter and history period. A dash means no reading. With PawnIO installed, the separate sensor reader requests UAC once per session. Standard counters remain available if declined.
- Tweaker profiles. Choose settings, save a profile or export JSON. Opening and importing profiles do not query Windows settings. Choose Apply selected and confirm the listed changes. Restoration requires a local snapshot.
- USB maintenance. Start SHA-256 comparison manually in USB diagnostics. The cleanup preview retains all files. Review paths and names before sharing HTML, CSV or JSON reports.

## Compatibility and validation

Keep the existing catalog, sources, profiles and settings. The portable ZIP is for a fresh deployment. A network update uses the standalone x64 executable only. No driver is bundled for automatic installation. Older Intel drivers may expose no hardware GPU counters. Use an isolated Windows machine to test registry changes, rollback and power loss before deployment.

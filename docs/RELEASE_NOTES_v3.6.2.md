# Luma-ToolKit v3.6.2

USB catalog identity, responsiveness and resilience.

- Resolve compatible paths within the same application and explicit legacy mappings; never search every application for a shared executable name. Exact configured paths take priority; recognize narrowly scoped vendor-versioned installer names for DDU, CrystalDiskInfo, Total Commander, HWiNFO, MuMu, OBS Studio and HandBrake. Ambiguous or unrecognized file names require an explicit choice rather than executable substitution.
- Keep Installer and Portable variants separate. Preserve variants in JSON and retain custom files and paths.
- Repair the selected storage root instead of the launcher's disk; do not generate retired stock paths, Drivers or old profile folders. Detection remains read-only. Align the standalone initializer and distribution template with the canonical catalog and remove obsolete empty template placeholders only.
- Separate catalog availability from expensive executable version metadata; move initial catalog scanning and subsequent enrichment off the WPF dispatcher. Virtualize catalog groups and manage/install rows while preserving a single scroll surface. Invalidate stale snapshots on media changes.
- Protect existing configuration on read/parse errors, preserve local launch policy, and keep downloaded files subject to the existing security gates.
- Handle cancellation of download/preparation without killing a running installer; reject ambiguous ZIP executable selection. Require real confirmation for security-critical actions and overwrites.
- Offer explicit USB launch or a new/previous session desktop copy. Check free space and reject recursive copies and linked source/destination paths.
- Remove the duplicate Happ stock entry for newly initialized configs; preserve existing user-authored records.

No automatic file moves/deletions, and no new mandatory integrity scan of existing local programs. The portable ZIP and standalone executable are distributed with a release checksum manifest.

See [manual test checklist](MANUAL_TEST_CHECKLIST.md) for physical Windows/USB validation.

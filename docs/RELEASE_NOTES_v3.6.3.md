# Luma-ToolKit v3.6.3

USB catalog diagnostics and bilingual portable documentation.

- Add an explicit read-only USB inventory showing configured and resolved program paths, scoped candidates, missing entries, empty app/variant folders, and same-name folders.
- Add optional cancellable SHA-256 content comparison for nonempty same-size files. Matching bytes do not merge application identities, including LDPlayer 9 and 14.
- Allow user-confirmed catalog-only binding of missing registered primary executables; revalidate scope, file metadata and media identity, and reset stale launch arguments and unattended flags.
- Exclude Office update packages and obvious uninstaller executables from primary matching candidates.
- Add search, issues-only filtering, visible counts, path details, an accessible diagnostics button and improved scan cancellation handling.
- Update the Russian and English repository and portable documentation. Both README files are included alongside the EXE.

No automatic file renames, moves or deletions. Existing local files remain exempt from mandatory integrity checks; downloaded files retain security gates.

The Windows CI startup smoke test does not constitute a full visual or physical-device UI test.

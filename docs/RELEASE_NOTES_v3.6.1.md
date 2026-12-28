# Luma-ToolKit v3.6.1

## Local application compatibility

- Removed mandatory SHA-256 and Authenticode launch checks for existing local applications, installers and package executables, including offline use.
- Existing files can be updated or replaced without matching stale catalog hashes or publisher metadata. Manual file verification is still available.
- Visual C++ Runtimes no longer requires the exact July 2025 file manifest, sizes or hashes. Any local package with install_all.bat and at least one EXE/MSI can be prepared, including additional files and subfolders. The configured folder, temporary staging, UAC, logging and installation history are retained.
- Newly downloaded files remain subject to HTTPS, hash/signature/publisher checks, safe ZIP handling and per-file confirmation for unsigned installers launched immediately by the queue.
- Release asset SHA-256 checksums, Windows protections, and Tweaker recovery integrity checks are unchanged.

Run only local files you trust. Luma no longer makes a trust decision for existing local executables.

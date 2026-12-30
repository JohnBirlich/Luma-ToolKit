# Luma-ToolKit v3.7.1

This maintenance release preserves all 3.7.0 application changes and consolidates Luma branding and release verification.

- The new L-shaped Luma icon is shown in both repository READMEs. The Windows application, title bar and tray use the same icon resources. A 1280 × 640 [repository preview image](social-preview.png) is included for consistent link previews.
- Windows release CI now verifies that all nine icon frames embedded in the actual published EXE match the checked-in Luma ICO, and that the executable has the requested product version.
- Russian and English documentation and portable guides are synchronized with the current catalog, version selection, icon behavior and dashboard.
- The system dashboard, optional consent-based PawnIO sensor helper, reversible Tweaker, seven read-only scripts, scoped installer matching, Office update-only classification, version picker, nine themes and responsive catalog from 3.7.0 remain included.
- 3DMark 11 and Cinebench remain excluded from automatic discovery of retired stock folders. Existing files are not removed.

## Verification

Publication remains gated on a successful Windows build, xUnit tests, exact executable icon and version verification, configuration and portable documentation parity, WPF startup/catalog/dashboard smoke test, and SHA-256 integrity checks.

PawnIO is not bundled or installed automatically. Unsupported hardware readings remain unavailable. See THIRD_PARTY_NOTICES.txt for bundled library attribution.

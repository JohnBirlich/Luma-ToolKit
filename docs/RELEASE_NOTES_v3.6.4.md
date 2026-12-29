# Luma-ToolKit v3.6.4

## Fixed
- Restore background application icon loading after catalog refreshes.
- Keep icon loading active across navigation and search, prioritizing visible cards without restarting the entire pass.
- Select icon candidates from the same application's inspected installed, portable and installer paths without changing executable resolution.

## Added
- Read vendor-declared MSI product icons from the read-only MSI database. No installation, custom actions or extracted files are involved.
- Retain the default placeholder for unavailable or unsupported icon resources.
- Add regression tests and update Russian and English documentation, including the portable package.

## Validation
- Windows CI for the functional change: 298 passing tests, WPF startup smoke and packaging.
- The tested candidate loaded 117 of 133 icons in 2.84 seconds against a physical USB library. Missing or unsupported resources retain placeholders; visual inspection was not performed.
- Local program files, launch paths and configuration were not modified by the icon reader.

## Updating
Close the launcher, back up your configuration and Data, and replace the executable and documentation. Do not overwrite your Programs library or personalized JSON files. Verify release assets against SHA256SUMS.txt.

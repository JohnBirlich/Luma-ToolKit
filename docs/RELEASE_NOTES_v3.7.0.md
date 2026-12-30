# Luma-ToolKit v3.7.0

This release combines the catalog, interface, and system dashboard improvements developed since v3.6.4.

## System dashboard and Tweaker
- New compact, responsive hardware dashboard using LTK theme resources, live CPU, RAM, network and local-volume indicators.
- CPU uses Windows Processor Utility instead of processor time; GPU engine utilization is matched to the physical adapter's LUID. Unsupported counters remain unavailable rather than showing false zeroes.
- Optional LibreHardwareMonitor 0.9.6 / PawnIO hardware sensors. PawnIO is not bundled or installed automatically. When access requires elevation, only a separate read-only sensor helper requests UAC; the main launcher remains unelevated.
- New verified, reversible tweaks and seven read-only diagnostic scripts. High-impact changes remain excluded from automatic bulk application.

## Catalog and interface
- More accurate executable matching, separate treatment of missing files and manual selection, and a compact installer-version picker. Office 2007 service packs are no longer treated as full Office installers.
- Removed 3DMark 11 and Cinebench from the bundled catalog, automatic folder creation and discovery of their retired stock folders. Existing program files are never deleted.
- Repaired icon refresh across themes, updated application and sidebar icons, improved responsive card grids, and extended Russian/English localization.

## Verification and limitations
- All automated tests must pass before publication. Hardware sensors depend on the device, driver and permissions. Unsupported temperatures, GPU engines, fan RPM, voltage and FPS are explicitly unavailable.
- The portable launcher does not install PawnIO or change system protection. Obtain the official signed driver separately from https://pawnio.eu/.
- See THIRD_PARTY_NOTICES.txt for bundled library attribution.

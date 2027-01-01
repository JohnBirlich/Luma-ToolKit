# Luma-ToolKit 4.1.1

- Detect PawnIO on the current Windows installation rather than relying on cached library state.
- Offer the official signed 2.2.0 installer on explicit request, either offline from the portable package, from a selected file, or via a pinned HTTPS download. Require UAC and verify size, SHA-256 and Authenticode before execution.
- Recheck driver availability after setup and enable sensor readings when supported. Standard Windows metrics remain available if installation is declined.

The full portable ZIP includes the unmodified official installer for offline use. The standalone EXE can use an existing local installer or download it on request. Install the normal signed edition only; no automatic driver installation. Windows may require a restart. Available sensor readings depend on hardware and permission.

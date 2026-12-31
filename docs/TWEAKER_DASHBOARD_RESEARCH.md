# Tweaker and system dashboard — source review and implementation scope

## What we use from the five reviewed projects

| Project | License | Relevant concepts | LTK decision |
| --- | --- | --- | --- |
| [WinUtil](https://github.com/ChrisTitusTech/winutil) | MIT | Declarative tweak configuration, presets, taskbar/Explorer preferences, repair tools | Adapt individual UI settings to LTK's existing native registry catalog; do not copy the complete presets or remotely execute its script. |
| [Optimizer](https://github.com/hellzerg/optimizer) | GPL-3.0 | State auditing, power plans, startup/cleanup and network inventory, hardware information | Implement independent read-only diagnostic scripts; distinguish an observed state from a saved rollback snapshot. |
| [Sparkle](https://github.com/thedogecraft/sparkle) | GPL-3.0 | Six dashboard information cards and background-cached hardware queries | Recreate the card layout with original WPF and Win32/DXGI telemetry; no Electron or shell dependency on a 100 ms tick. |
| [ZeroHook](https://github.com/GS-ZeroHook/ZeroHook) | GPL-3.0 | On-demand health, disk, device, game/performance diagnostics | Add system, storage and Windows event summaries; leave high-frequency hardware tracing, driver/hook changes, security exclusions and undocumented gaming changes out of the default profile. |
| [GTweak](https://github.com/Greedeks/GTweak) | BSD-3-Clause | WPF settings and hardware monitoring, Explorer/taskbar settings, import/export concepts | Adapt independently implemented registry preferences and native CPU/RAM counters. Profile JSON contains allowlisted goal IDs and actions. |

Relevant source locations: WinUtil `config/tweaks.json`, Optimizer `Optimizer/Activity/TweakAuditEngine.cs`, `PowerPlanHelper.cs`, Sparkle `src/main/system.ts`, `src/main/gpu.ts`, `src/main/cache.ts`, `src/renderer/src/pages/Home.tsx`, GTweak `.Source/GTweak/Modules/Tweaks/InterfaceTweaks.cs`, hardware/monitoring providers, ZeroHook `ZeroHook.ps1`. The table records the reviewed functionality, not a claim that every tweak in those projects was ported. LTK is GPL-3.0. No third-party executable or third-party source file is bundled; the implementation is original, with source references for the functional research. Any future verbatim source reuse requires retaining the applicable license and copyright notices.

## Visible Tweaker, individual choice and rollback

All system sections remain visible; there is no hide/reveal protection mode in the Tweaker UI. Bulk application is a limited profile, not a claim of universal safety. Security, recovery and boot changes are still excluded from bulk application and require separate confirmation. The existing per-device/per-user v2 backup journal, build checks, verification and rollback remain in place. Disabling security protection, manipulating drivers/boot configuration, irreversible component removal, changing system update behavior, and running remote scripts are not treated as generally safe performance optimization. No new such automation is added in this change.

Eight new independent preferences:
- Windows 11 taskbar End task (23H2+; force-ending an app may lose unsaved work).
- Windows 11 left-aligned taskbar.
- Hide Task View button.
- Turn off global window snapping.
- Show empty removable drives.
- Restore open Explorer windows at sign-in.
- Show the This PC desktop icon.
- Request detailed crash information (may vary by Windows build; no crash prevention).

The registry preferences use explicit user choice and snapshot-based restoration; they are excluded from bulk profiles. They are distinct from the existing Snap Layout flyout, Taskbar animation, Explorer visibility and other settings. Windows support is checked against the relevant minimum build, not assumed solely from a setting being present in another tool. No Windows settings are changed merely by opening LTK.

## Bundled diagnostic scripts

Seven read-only scripts are embedded as resources, and can be copied to `Scripts/LTK-Diagnostics` by explicit request in Scripts. No script is automatically run, no existing file is replaced, and no files are removed by cleanup preview.

- System inventory; storage health; local network status; power status; startup inventory; bounded cleanup preview (partial status when capped); Windows error summary.
- The scripts do not install software, alter security protection, send telemetry, execute downloaded code, or print serial numbers. Network configuration appears locally only.
- Script file syntax is parsed in Windows CI without execution. Application tests validate resources, no overwrite and media checks.

## Dashboard

Overview samples physical RAM every 100 ms and uses PDH Processor Utility and hardware GPU engine counters at roughly one second intervals. GPU selection uses the DXGI LUID and excludes software adapters. History uses sample timestamps. Unsupported counters stay blank. The separate LTK.Sensors process requests elevation once per session for PawnIO. Sensor availability depends on the driver and hardware.

Profile import only loads choices. Apply reads selected states, lists changes and asks for confirmation before writing. Restoration requires a local snapshot. Verify real modifications in an isolated VM.

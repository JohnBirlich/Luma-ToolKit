# Tweaker and system dashboard — source review and implementation scope

## What we use from the five reviewed projects

| Project | License | Relevant concepts | LTK decision |
| --- | --- | --- | --- |
| [WinUtil](https://github.com/ChrisTitusTech/winutil) | MIT | Declarative tweak configuration, presets, taskbar/Explorer preferences, repair tools | Adapt individual UI settings to LTK's existing native registry catalog; do not copy the complete presets or remotely execute its script. |
| [Optimizer](https://github.com/hellzerg/optimizer) | GPL-3.0 | State auditing, power plans, startup/cleanup and network inventory, hardware information | Implement independent read-only diagnostic scripts; distinguish an observed state from a saved rollback snapshot. |
| [Sparkle](https://github.com/thedogecraft/sparkle) | GPL-3.0 | Six dashboard information cards and background-cached hardware queries | Recreate the card layout with original WPF and Win32/DXGI telemetry; no Electron or shell dependency on a 100 ms tick. |
| [ZeroHook](https://github.com/GS-ZeroHook/ZeroHook) | GPL-3.0 | On-demand health, disk, device, game/performance diagnostics | Add system, storage and Windows event summaries; leave high-frequency hardware tracing, driver/hook changes, security exclusions and undocumented gaming changes out of the default profile. |
| [GTweak](https://github.com/Greedeks/GTweak) | BSD-3-Clause | WPF settings and hardware monitoring, Explorer/taskbar settings, import/export concepts | Adapt independently implemented registry preferences and native CPU/RAM counters. Export/import of user-approved preset IDs is a potential later feature. |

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

Six cards are added to the existing Overview; legacy catalog/profile/USB statistics remain below. CPU use is calculated from deltas reported by [GetSystemTimes](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getsystemtimes); RAM uses [GlobalMemoryStatusEx](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-globalmemorystatusex). A dedicated 100 ms background timer samples CPU/RAM independently of WPF rendering. A requested 100 ms UI pulse reads only the latest immutable result without queueing overlapping samples. The pulse and background reader stop outside a visible, non-minimized dashboard. A one-time log distinguishes measured sampling interval from actual presentation interval under load. Unknown counters display an em dash; systems spanning more than one 64-processor group do not report a misleading aggregate.

Static inventory is cached per process. GPU model and dedicated VRAM come from hardware DXGI adapter inventory (first enumerated physical adapter, not shared/system memory); RAM type is from bounded read-only [SMBIOS firmware inventory](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-getsystemfirmwaretable), if supported. The disk card displays system volume capacity/free space, not an assumed physical disk model, and refreshes about every three seconds. The tweak card reports the number of known applied states from the existing cache, not guessed values. No WMI, external PowerShell process, registry writes or disk queries occur on every 100 ms UI refresh.

The initial UI code is tested by Windows CI/build and should be validated on an isolated Windows candidate; hardware not reliably available on a given PC is unknown, not simulated. Real registry mutations and rollback, USB interruption, and live visual switching must be tested separately on a controlled system/VM.

## Deferred / deliberately not copied

The task is not a blind concatenation of five projects. We avoid duplicate features that LTK already offers, unsupported/obsolete settings and changes whose impact depends on specific hardware/drivers. Firmware, driver installation, partition changes, system restore deletion, deprovisioning system components, process-hook restrictions, and other high-impact operations need separate per-feature design and VM validation. They are not swept into the bulk profile. Future options: verified physical disk model, opt-in GPU utilization with reliable counters, separate user-triggered frame pacing diagnostics, preset export/import with preview, and a dry-run application cleanup inventory. Each should have its own tests.

# 3750-03 — unified dependencies and lifecycle

R3 GS3-O17, GS3-O18, GS3-O21 (partial). Base 739ce3c3 / CI 48015120147 PASS.
- suite/dependencies.json is the authoring manifest for external required/optional and build-only dependencies. Generated C# and installer constants are drift-checked. Existing pins remain authoritative; no new trust roots.
- WebView2 registry version admission uses equivalent strict four-component checks, independent hive probing. No claim that a registry entry proves executable integrity.
- CoreStartupScope wraps the existing pre-tray performance governor and cancellation hook. Compensations run in reverse order on partial failure, and ownership transfers to the tray on success. Existing shutdown steps use the same fault isolation helper. Full tray constructor rollback, deadlines and dependency-ordered migration remain open.
- Existing plugin compatibility workflow runs against the real 3750 host with pinned Crawler/Chronikologio, ABI and UI unchanged. Media Suite remains an independent Electron app and is tested separately by that workflow. New taskbar/DeskStrip media IPC not yet implemented.
- No required PowerShell 7 or Opsis.UI 0.7.0. No merge or release. Local uncommitted Claude Code work unavailable.
- Follow-up: first provider CI 48016328916 failed on a stale exact 3600 metadata assertion before plugin loading. Update it to exact 3750 on this branch, retain the previous release branch and all ABI/hash gates. Added real installer compile on Windows 2025 using the existing Authenticode-verified Inno Setup acquisition, only checksum evidence uploaded. Full install/upgrade/uninstall still separate.

- Follow-up 3750-03: Inno compiled the actual installer in 48016787374 but textual FileVersion assertion failed. Compare both numeric PE file/product versions exactly; retain strict failure on mismatch and record actual strings and SHA256. Reject invalid startup callbacks before any action. No installer distribution or physical certification.

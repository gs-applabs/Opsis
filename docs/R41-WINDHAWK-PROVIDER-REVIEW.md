# R4.1 GIGA 45A — Windhawk provider admission (2026-12-19)

Upstream references:
- https://github.com/ramensoftware/windhawk/releases/tag/v1.7.3
- https://github.com/ramensoftware/windhawk/releases/tag/2.0.0-beta.1 (1b0004c)
- https://github.com/ramensoftware/windhawk/wiki/Creating-a-new-mod
- https://github.com/ramensoftware/windhawk/wiki/Mods-as-tools%3A-Running-mods-in-a-dedicated-process

The stable 1.7.3 fixes a sandboxed-process regression; its inventory is passive. The 2.0 beta adds CLI, per-user settings, native backup/restore, optional compiler, tool mods, and experimental external mods. OPSIS does not install or activate mods, launch tool mods, execute UI extensions, or enable external mods. The existing eight targets and six typed scalar settings remain the only reviewed write surfaces. No arbitrary registry write or elevation fallback.

The existing optional CLI adapter now requires one unambiguous standard installation, signed executable pair and reviewed 2.0 product family; an actual schema-1 response still required. 1.x without a CLI is reported as inventory-only. No claim that all 2.0 prereleases are certified. The existing backup schema lacks a provider-specific user/portable scope, so writes and original-value review fail closed for those scopes instead of reusing a global backup. Passive inventory and read-only current/default/dynamic choices remain available where CLI is admitted. A future scope-bound migration must not reinterpret old backups. Typed writes now check the reviewed original even on non-restore edits; existing current-value, receipt and readback checks remain.

Limitations: no actual signed provider installation tested in this pass; registry scope detection intentionally rejects missing/ambiguous evidence; official stable CLI unavailable. Product version check is family admission, not exact binary release certification or publisher pin. No new criterion credit. PASS44C four standard CI workflows passed; 44A SDK2 startup failure and 44B art export failure are retained in historical evidence, not erased.

## GIGA 45B — explicit UI admission

Separate passive inventory, read-only settings/defaults/options, backup-linked review and write admission in the existing forms. Global scope failure prevents opening an original-value editor, including from the sorted review grid; existing scalar editor checks read-only admission before enabling edit/restore. Backend remains authoritative and does not elevate. No unreviewed dynamic value is promoted to editable. Fresh CI and signed provider live verification pending.

## GIGA 45C — seven additional reviewed presentation scalars

Inspected upstream mod source annotations and corresponding runtime setting readers: `taskbar-tray-system-icon-tweaks` 1.3.2, blob `eb905554c8b304749e0e019a242987d0acf38585` ([source](https://github.com/ramensoftware/windhawk-mods/blob/main/mods/taskbar-tray-system-icon-tweaks.wh.cpp)); `explorer-command-bar` 1.3.0, blob `026eaf82feade2caee99fb52d1239b5457bc298c` ([source](https://github.com/ramensoftware/windhawk-mods/blob/main/mods/explorer-command-bar.wh.cpp)). The actual annotated types and Wh_GetIntSetting consumers agree. Added grayscale battery, visible show-desktop size (8–40), settings item position (-1–20), secondary bar placement, disabled rather than hidden inactive commands, dropdown chevrons and hover delay (200–1500 ms). Bounds are authored conservative UI choices, not provider maximums. Existing out-of-range values are read/restored without coercion through the existing guarded path. Hover delay has effect only when enabled separately in Windhawk. No edit to nested custom commands, arbitrary scripts/paths/shortcuts or privacy indicator visibility. The six previous scalar entries remain, total 13. Existing eight theme target keys remain. Exact installed mod build, live effect and signed provider compatibility are not certified; scalar types must still be observed in the actual CLI before writing. No source code or binaries from the external mods bundled.

## GIGA 45D — design gate coverage correction

PASS45A (50499948325) and 45B (50500093991) design checks failed because NativeShellThemeBridge paths match the gate's Theme path rule. Appended explicit nonvisual rationale and path coverage for the service changes from 45A–C, without weakening the audit or rewriting prior entries. Fresh CI pending.

## ULTRA 52G — launch-boundary re-admission
The existing read/backup/receipt protocol is preserved. While holding both signed binaries, writes repeat current native-write, configured-provider and competing-owner admission; the selected CLI path is rechecked for reads and writes. The final callback binds the reviewed profile and backup, then global scope and OPSIS owner are checked immediately before process launch. No new mods, settings or privileges. This narrows stale admission but cannot serialize third-party edits or prove an exact live Windhawk installation. Live signed-provider acceptance remains pending.

## 52G metadata correction
Initial design evidence run 50580688056 failed on the new record's missing decisions field. Completed the record without modifying implementation, tests, prior evidence, or gate schema.

## 52I — append-only process error recorded
52H corrected the missing decisions field in place, which violated the append-only policy and failed run 50580788800. Retain the current entries unchanged; archive both exact versions in `docs/merge-r41/P52-WINDHAWK-EVIDENCE-HISTORY.json` and append an explicit evidence note. Both failed checks remain part of the record. The gate and tests are unchanged; no visual or runtime behavior change.

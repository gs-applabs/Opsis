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

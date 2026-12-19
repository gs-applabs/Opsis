# Permanent design reference standard — OPSIS Spectrum / GS App Labs

Scope: every design task, regardless of roadmap or era. Apply this standard to all OPSIS Spectrum surfaces. It is also the proposed common design contract for the other GS App Labs repositories; they are not changed by this commit.

## Mandatory workflow
1. Inspect the existing implementation, brand assets, shared library, parallel branches and prior design decisions. Identify the exact target and the user task.
2. Research relevant real products, primary specifications, contemporary screenshots and technical design documents. For historical restoration use the shipping version, edition, theme and period, with distinct references for every era and control. For original artwork study applicable design precedents without copying protected resources.
3. Register sources with links, source type, date or version, target surface, decisions, planned evidence and unresolved limitations in design-reference-register.json. Record explicit unknowns. Do not treat generated previews as historical evidence.
4. Implement in the actual rendering path and shared owner, not preview only. Record dimensions, typography, color/material, geometry, icon silhouette, interaction and states where relevant. Keep accessibility, keyboard, reduced motion, DPI and localization.
5. Check every affected state and both normal and exceptional cases; compare actual screenshots with reference screenshots where historical fidelity is required. Validate across platform/DPI as applicable. Never mark screenshot/physical tests as passed unless evidence exists.
6. Keep records versioned and append a new unique entry for each design pass; do not erase unresolved previous evidence. Record source licenses and use original authored or appropriately licensed assets. No subscriptions required by default.
7. For nonvisual maintenance inside a candidate design path, append an explicit nonvisual record explaining why there is no design impact. No exemption for visual or interaction changes.

## Coverage
- All app pages, forms, dialogs, navigation, dashboards, tables, graphs, layouts, tooltips, menus and accessibility.
- All shells, taskbars, Start menus, Explorer, system tray, controls, icons, themes, colors, fonts, materials, effects, transitions and animations.
- Widgets, weather/seasonal visuals, wallpapers, backgrounds, galleries, splash screens, intros, logos and installer screens.
- Design system, shared UI and reusable components. Original Spectrum Signature must have independent references and design rationale; not a historical clone.
- Preview parity: previews must be tied to the actual component or explicitly labeled schematic.
- Linux and Windows equivalents where applicable; historical Windows references do not imply native Linux fidelity.

## Register and gate
The machine-readable register records changes per pass. The CI gate flags likely visual paths (UI/widgets/appearance, shell-related files, assets and common visual extensions). It requires a new entry covering each changed candidate path and actual reference URLs for design entries. Some logical changes are conservatively flagged; record them as nonvisual only when justified. Paths outside the detector are still governed by the policy. Human/source review is required: the gate verifies record coverage, not source truth, legal status, historical fidelity or actual screenshot equality.

Historical references: [shell fidelity](R41-HISTORICAL-SHELL-FIDELITY.md), [control references](R41-HISTORICAL-CONTROL-REFERENCES.md).

## Historical correction contract (R4.1 PASS47C)
The append-only rule remains. The structural gate recognizes only the exact known PASS41B missing `reason` linked by PASS47C with identical paths and all required rationale fields. Original evidence and failures remain unchanged. Other entries still require their own reason; a design entry cannot be exempted by the link. The 3800 development workflow now also checks cumulative design coverage from PASS40. This is structural evidence, not visual acceptance.

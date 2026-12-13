# OPSIS PrismVeil — 3750 material preset and Aero-inspired roadmap

Working product-feature name, not a legal trademark clearance. The complete name is distinctive in preliminary public web search; standalone Prismveil is used elsewhere. Before release, review confusingly similar marks via TMview/EUIPO, WIPO and relevant markets (software classes 9 and, where applicable, 42). Do not use Microsoft Aero branding or copy visual assets.

## Existing architecture

- `lib/Opsis.Glass.dll`, `GlassService`, `GlassPolicy`: shared adaptive GPU glass for owned desktop surfaces. Windows 11 hardware, accessibility, fullscreen, power, remote and safe-mode policy remain authoritative.
- `DesktopMaterials`: the existing Containers, DeskStrip and Widgets material owner. PrismVeil is a persisted original material tuning and an explicit per-surface choice. Editing the material uses the existing Custom mode.
- `Appearance/WindowEffects.cs`: separate existing native window-frame DWM attributes; Explorer Acrylic is already present. Native content may remain opaque. This pass does not make arbitrary application content transparent.
- `Appearance/TaskbarLook.cs`: existing native taskbar appearance owner, not changed in this pass.

## External references — research only, no source or assets copied

- https://github.com/Maplespe/DWMBlurGlass — LGPL/GPL-3.0, global DWM effects and reflection.
- https://github.com/ALTaleX531/OpenGlass — GPL-3.0, frame restoration via private DWM mechanisms; update fragility.
- https://github.com/MicaForEveryone/MicaForEveryone — MIT, DWM backdrops.
- https://github.com/Maplespe/ExplorerBlurMica — LGPL-3.0, Explorer content treatment.
- https://github.com/TranslucentTB/TranslucentTB — taskbar materials.
- https://github.com/ramensoftware/windhawk — GPL-3.0, shell customization.
- https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/ne-dwmapi-dwm_systembackdrop_type
- https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/nf-dwmapi-dwmenableblurbehindwindow — legacy blur call does not give the old blur effect from Windows 8 onward.

## Acceptance and future scope

Current: explicit per-surface preset, persisted settings, existing GPU/blur/solid fallback, native settings roundtrip tests. No new renderer, injection, DWM patch, binary, third-party dependency or asset. No physical appearance verification yet.

Next within existing roadmap owners: real frame backdrop readback and ownership-safe restoration; conflict and unsupported-build admission, optional Explorer visual scope, coordinated taskbar/Start surfaces, real high-DPI multi-display and GPU/fallback/contrast tests, performance and recovery checks. Full legacy Aero equivalence and global application-content transparency remain unimplemented; do not describe them as supported. No new weighted package or certification credit. Development 3750 only.

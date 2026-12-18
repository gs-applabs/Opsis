# OPSIS 3.6.0.3800 — native shell capability parity

Active development line: OPSIS 3.6.0.3800. These capabilities are consolidated into the same product and release gate. Original source and evidence remain traceable through the integration commit `8d4c1f935e60fb9a68a7ab9ff71baa459a432cb0`. References are behavioral comparisons only; no external implementation is copied.

Status: inherited scoped evidence / partial / not started / not verified. All rows require exact current integrated runtime acceptance; inherited Windows observations are not current release certification.

| Id | Reference | Capability | Opsis today | Status |
|----|-----------|------------|-------------|--------|
| TB-01 | TranslucentTB, Windhawk styler | Native taskbar: clear, blur, acrylic, colour | Shell engine; CI (Server 2025) and Windows 11 Sandbox audits pass | SOURCE + PRIOR SCOPED EVIDENCE |
| TB-02 | TranslucentTB | A different look for desktop, maximized window, Start open | Separate look while a window is maximized; Start and search open not covered | PARTIAL |
| TB-03 | TranslucentTB | Own colour and opacity | Own colour (fixed opacity) | PARTIAL |
| TB-04 | Windhawk styler | Corner radius, floating/segmented shape, hide elements | Shell engine: rounded or floating shape; tray and clock can be hidden | PARTIAL |
| TB-05 | Windhawk mods | Icon size and taskbar height | Shell engine: small or large taskbar icons. Taskbar height not covered | PARTIAL |
| TB-06 | Windhawk mods | Clock and date format | Shell engine: clock with seconds or 12-hour format | PARTIAL |
| TB-07 | Windhawk mods | Volume by scroll wheel, middle click to close | Volume by scroll wheel over the taskbar, middle click to close | PARTIAL |
| ST-01 | Windhawk Start styler | Native Start menu background and corners | Shell engine restyles the background; verified on CI and Windows 11 Sandbox. Corners not done | PARTIAL |
| ST-02 | Windhawk Start styler | Hide Start sections (Recommended, All apps) | Windows preferences | PARTIAL |
| ST-03 | Start11, StartAllBack | Classic Start replacement | Opsis menu in XP, Vista, 7, 8 and 10 style, opened by the Windows key and Start button (CI and Windows 11 Sandbox). No jump lists or program folders; Store apps cannot be pinned | PARTIAL |
| NC-01 | Windhawk styler | Notification / quick settings background | — | NOT STARTED |
| EX-01 | Windhawk styler | File Explorer material | — | NOT STARTED |
| EX-02 | ExplorerPatcher | Classic context menu | `OpsisExplorer.dll`, context menu studio | PARTIAL |
| RM-01 | Rainmeter | Measures: time, CPU, RAM, disk, network, battery | Time, CPU, RAM | PARTIAL |
| RM-02 | Rainmeter | Meters: text, bar, line, image; several per skin | One text meter | PARTIAL |
| RM-03 | Rainmeter | Variables, styles, includes | — | NOT STARTED |
| RM-04 | Rainmeter | Click actions (safe subset, no arbitrary commands) | — | NOT STARTED |
| RM-05 | Rainmeter | Lua and third-party plugin DLLs | Refused on purpose (runs unknown code) | NOT PLANNED |
| WP-01 | Wallpaper Engine, Lively | Video, web, weather wallpapers with pause rules | Wallpaper host | NOT VERIFIED |
| WN-01 | Fences | Desktop containers | Native containers | SOURCE + PRIOR SCOPED EVIDENCE |
| WN-02 | FancyZones | Snap zones and layouts | Zone snap, AutoTile | NOT VERIFIED |
| WN-03 | DisplayFusion | Per-monitor profiles | Per-monitor wallpaper | PARTIAL |

## Older Windows experience (XP, Vista, 7, 8, 10)

Personalization has one tile per version and "Back to my settings". Each tile sets taskbar look, Start button
picture (own artwork, full taskbar height on XP), Start menu layout, theme and accent, title bars, Explorer
options, classic right-click menu and background. Prior scoped Windows 11 Sandbox observation (2026-12-14, not integrated-head certification): the five tiles and the
restore pressed inside a running Opsis; taskbar, screen and menus change and come back. Explorer restarts once
after a tile (said in the confirmation). Prior CI (Server 2025) passed the five eras and restore. Windows logos and
Microsoft artwork are not used, so the look is close but not identical. Not checked: several monitors, other
display scales, real hardware.

## Stability rules for every engine feature

1. Off until the user picks it; one switch back to the Windows look.
2. Nothing stays changed after Opsis exits or crashes.
3. An Explorer crash after loading falls back first to a simpler look, then off; never a restart loop.
4. Not loaded next to another program that restyles the same surface.
5. Says so when a Windows update moved the element it restyles; never guesses.
6. Every feature has a step in `tests/Opsis.AppearanceAudit` that checks pixels, Explorer's process and restore.

## Platform limits

- The engine is x64 Windows 11 only. ARM64 needs its own build of `OpsisShell.dll`; Current product minimum remains Windows 11 24H2 (26100), x64; no Windows 10 support claim.
- The installer and binaries are not code-signed, so antivirus products may question a module loaded into Explorer.

## Current integrated acceptance

The existing ShellAuthorityManager now gates admission of the native taskbar, Start style, classic Start and native taskbar gestures against the companion owner, pending journal and compatibility holds. Explicit companion selection refuses conflicting saved native choices; restore paths remain available. Native module compile, runtime owner handoff under simultaneous requests, exact current Windows shell, installer rollback and physical acceptance remain open. No second active roadmap: see the unified GS App Labs R4.1 registry.

## R4.1 integrated development evidence — 18 December 2026, PASS 12

- Exact candidate 2973ff414f4cb7f0a636c76fc8cfcc2028dddce3: Core Foundation 50299308555, installer upgrade 50299308561, and plugin compatibility 50299308559 all succeeded. The preceding Explorer strict Unicode session-decoding candidate 46dd3166db56448c6de45a1b6ec5c1d859fffec0 also passed all three workflows. This is scoped automated software evidence; not physical Aero or multi-monitor acceptance.
- Windhawk review 1151b8a654b3dd6fd19708a22835554fd8f9b966: primary theme settings now bind the actual observed value, original backup and active profile to the existing guarded CLI write. Unknown current values are preserved until explicit replacement; restore shows the exact reviewed original. Existing typed and primary settings continue to share the same operation gate and provider compatibility checks. No external mod installation, update, elevation, additional hook or CLI protocol expansion.
- Review  f61aaecf3ae2cd9e23155fb110b498812f014275: sortable comparison rows retain their exact setting key; Enter activates only a reviewed scalar. Bounded exact typed backup reads, UTF-8 BOM compatibility and responsive provider UI. Reduced-motion mode retains a nonanimated busy indicator.
- Core CI ba2969ca421ecc4890cb4924801bb9cd709f5e85 now runs the Quick Settings and Windhawk source-contract tests. These are structural checks, not a live Windhawk fixture.
- Shell preview 665d3d1a66de103a801fb065d1f4d33892198b81: existing authored era artwork, separate classic places column, wider Windows 8-style schematic, recipe-specific taskbar thickness, relative button widths, alignment and Task View; accessible recipe description includes thumbnail policy. The preview remains a schematic, not original Microsoft assets, screenshots or a physical compositor measurement.
- Exact candidate CI 50303090297, 50303090151 and 50303090178 pending at readback. The remaining real Windhawk CLI/mod compatibility and external-provider ownership acceptance, native shell rendering, physical mixed-DPI/multi-monitor QA and full branch reconciliation are still open. No release promotion or new full-roadmap criterion credit.

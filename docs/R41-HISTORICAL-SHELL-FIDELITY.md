# R4.1 historical shell fidelity reference baseline

The six profiles are reconstructions of retail default shells, not copies of Microsoft resource files. The native Windows owner remains separate.

| Era | Typical UI type | Folder at large size | Reference shell |
|---|---|---|---|
| XP | Tahoma 8 pt (Luna) | horizontal yellow | Luna, two-column Start |
| Vista | Segoe UI 9 pt | upright, perspective, yellow; teal personal folders | Aero, orb, dark glass Start |
| 7 | Segoe UI 9 pt | upright, perspective, yellow; libraries distinct | Aero, superbar and orb |
| 8 | Segoe UI 9 pt | upright inherited desktop folders, separate flat UI glyphs | Start screen, flat desktop chrome, ribbon |
| 10 | Segoe UI 9 pt | upright retail folder, ribbon and flat controls | Start list/tiles, square chrome |
| 11 | Segoe UI Variable for modern surfaces; Segoe UI for legacy GDI fallback | horizontal Fluent folders | centered taskbar, modern Start/command bar |

References: [Microsoft Windows 7 icon guidelines](https://learn.microsoft.com/en-us/windows/win32/uxguide/vis-icons), [Microsoft UI fonts](https://learn.microsoft.com/en-us/windows/win32/uxguide/vis-fonts), [Windows 11 typography](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/typography), [Microsoft Windows 10 Insider 21343 folder orientation transition](https://blogs.windows.com/windows-insider/2021/03/24/announcing-windows-10-insider-preview-build-21343/), [Microsoft Vista Explorer reference screenshot](https://learn.microsoft.com/en-us/windows/win32/uxguide/images/vis-icons-image22.png), [historical screenshots](https://www.versionmuseum.com/history-of/microsoft-windows), [Explorer timeline](https://gekk.info/articles/explorer.html).

## Acceptance (distinct hashes alone are insufficient)
- Compare all 37 role IDs against contemporaneous UI references for each era. Historical shared assets may legitimately be similar; recoloring is not evidence of fidelity.
- Verify representative small and large icon versions (16, 24, 32, 48, 96, 256 px); compare silhouette, orientation, shadow, composition, alpha, legibility, and actual render in Start and Explorer.
- Verify taskbar, tray, chrome, Start, menus, toolbars, file views and typography at 100/125/150/200% DPI, Greek/English, active/inactive/hover/pressed/disabled and high contrast. Exercise shell switching and restoration; no OS-wide font replacement.
- Store only original authored assets, licensed assets or local user-owned resources under the established asset owner. Record provenance. No Microsoft font files in installers or repository.
- Current change covers upright folder geometry and shared typography in OPSIS-owned shell components; the full reference matrix, native system icon integration and screenshot comparison remain open until evidenced.

## Per-control evidence
See [historical control reference ledger](R41-HISTORICAL-CONTROL-REFERENCES.md). Distinguish shipping desktop Win32, modern app controls and genuine inherited design; incomplete visual surfaces must remain open.

## Repository-wide design evidence
All visual and interaction work, including original Spectrum design, is governed by [DESIGN-REFERENCE-STANDARD.md](DESIGN-REFERENCE-STANDARD.md). Historical references are a specialized part of the central design register, not an exception limited to this pass.

## PASS 23 — Explorer header topology
XP standard buttons above address; Vista/7 address/search above command row, Up retained as an OPSIS extension outside the location row; 8/10 command row above navigation/address; 11 targets the 23H2-style tabs/address/command order, not the initial 2021 release. Sources and limitations in design-reference-register.json. This does not certify native Ribbon, breadcrumb, task-pane or command-bar fidelity. All original companion commands remain available.

## PASS 25 — navigation and task pane
The XP left-hand file task links use existing commands. Vista and later companion profiles now expose local ancestor breadcrumbs with editable text retained; this reflects the historical change from XP path address to Vista hierarchy. Scope and actual sources in the design register; the task pane and address control remain authored approximations, not a fully certified replica.

## PASS 26 — icon role and size evidence
The Computer, Network and Devices companion roles now have independent drawings and size-aware variants. The XP Network Places role is distinct from the two-monitor tray activity indicator. The archived 2001 XP icon guide specifies 16/32/48 sizes and simplification at 16 pixels; Vista/7 guidelines similarly distinguish small artwork. A 6-era × 37-role × 3-size smoke matrix is authored, not visual certification. The design register records reference sources and uncertain resource-level mappings. No extracted Windows icon binaries are added.

## PASS 27 — Ribbon command organization
Windows 8/10 now use a functional companion Ribbon subset, with Home and View groups based on 2012 Microsoft and 2015 Windows 10 reference screenshots. OPSIS session tools remain separately identified in File; cancellation/profile selection remain always visible. Share and contextual tabs are not fabricated. Native Ribbon geometry, collapse/QAT, dropdown chrome and scrollbars remain open; see design-reference-register.json.

## Combined PASS 28–29 — command usability and taskbar
8/10 Ribbon now has a fixed functional Quick Access Toolbar and explicit collapse/expand, with profile and cancel controls still visible. 7/8 active taskbar highlights are frames, not a modern underline. Full source and acceptance limitations in design-reference-register.json.

## PASS 30A — reviewable component-art evidence
The hosted Core Foundation workflow exports all 37 roles × 6 eras × 6 sizes (16/24/32/48/96/256) as 1,332 PNG files, 36 era/size contact sheets and six state/control sheets using production art methods. The manifest identifies source commit and run, and hashes each individual icon. The exporter requires an empty output directory, never downloads references or changes the desktop. This is an evidence producer only: it is not a full-window screenshot, historical match score, physical monitor DPI test or acceptance result. Review still requires contemporaneous sources and actual live-shell images.

## PASS 30B — remaining control coverage
Both companion file and places lists now attempt historical scrollbar paint using measured native geometry; modern volume trackbar uses era-specific art and real value, dropdown field outline uses native item bounds. The evidence sheets include scrollbar and modern slider artwork. Native nonclient painting is explicitly provisional; real drag/keyboard and DPI/host repaint verification remain necessary.

## PASS 31A — historical shell state and power affordances
XP lighter notification area and labeled taskbar preview, independent XP/Vista power signs, actual endpoint scalar/mute and local link type, and Windows 11 shared Quick Settings invocation are wired into the companion shell. The read-only snapshot is shared across displays and returns unknown when stale. Caption requests distinguish small classic rounding, square 8/10/maximized, and 11 host rounding; exact native corner geometry and true Aero glass are not certified. Full sources and limitations remain in the design register.

## PASS 31B — identity-based taskbar groups
Windows 7–11 group verified explicit window AppUserModelIDs only, with individual window selection, foreground membership highlighting and freshness/identity guards. Unknown identity remains separate rather than guessing by title. No process-level or implicit OS grouping, pinned launch merging or native group thumbnails claimed. See design-reference-register.json.

## PASS 32A — grouped compositor thumbnails
The existing TaskbarWindowPreview owner supports 2–6 admitted explicit AppUserModelID members, each with a separate DWM relationship and activation target. All identities and capture permissions are revalidated, and large/blocked groups retain the member menu. Native group chrome, Peek isolation, individual close and physical compositor acceptance remain open. See central design register.

## PASS 32B — actual compositor lifecycle gate
Existing single preview follows era typography and palette. Group handles are released on destruction and the group closes on DPI change to avoid stale rectangles. The existing TaskbarVmSmoke now checks two real DWM relationships in one popup and cleanup when one member disappears; a dedicated hosted Windows workflow runs without restarting Explorer. This is separate from historical visual or physical DPI certification.

## PASS 32C — automatic destination lists
Explicit AppUserModelID task buttons offer demand-only Recent/Frequent categories, using Windows IApplicationDocumentLists with conservative privacy and safe local destination admission. No synthetic history, shell link execution, automatic launching, or native list mutation. Full native Jump Lists, custom tasks/pinning and interactive API acceptance remain open.

## PASS 32D — independent EPIFANEIA effects
Shared static reflection renderer for real custom caption and schematic preview; active/inactive intensity, Vista/7 reflective streaks, no backport to modern profiles. Read-only DWM composition and colorization observations, explicit build 22621 documented backdrop threshold, preview-only use of observed tint. Legacy blur is unavailable through the original API from Windows 8. No original compositor or desktop isolation claimed. Export includes reflection swatches; live appearance comparison remains open.

## PASS 33A — navigation, personal folders and logical icon DPI
XP Up uses the historical folder/green arrow metaphor; Vista/7 Up is an OPSIS extension. 8/10 share neutral arrow vocabulary instead of forcing distinct hashes. Windows 11 personal folders use distinct authored colored faces and integrated symbols; pre-11 upright folders retained. Archive role now uses compressed-folder imagery. Logical detail is independent of physical raster size and Explorer renders both small and large images directly at current DPI. Actual historical comparison remains pending.

## PASS 33B — utility roles and comparative evidence
Control Panel, Run, Search and shortcut overlay receive separate historical-family artwork. Shortcut arrow remains secondary at bottom left, without resolving targets. Evidence schema 2 adds 37 side-by-side role sheets from the production PNGs, all six eras and six pixel sizes, plus shared-hash groups. CI verifies all sheets exist. This is generated artwork evidence, not authentic reference images or a historical acceptance score.

## PASS 34A — actual artifact inspection and correction
Downloaded artifact 17297078010 for 1848975; verified 1,332 PNG dimensions, nonempty alpha and SHA-256, 37 role sheets, 104 shared-art groups. The documents and desktop sheets showed overly heavy large Aero contours, obscured XP folder face and generic monitor/landscape repetition. Corrected the production artist with fine large Aero outlines, feathered folder shadows, visible XP Documents lip and separate Desktop composition. Historical reference matching remains pending; no fidelity credit from hashes.

## PASS 34B — independent artifact integrity gate
The exact PASS 33B ZIP (SHA-256 ecacf9b5c87e13d17a845e5b64fa7f265c9e4cfe55652ef1dcbe4197abefaea8) was downloaded and independently verified: 1332 icons, all declared dimensions and hashes, PNG chunk CRC, 37 role sheets, 36 era/size sheets, six control sheets, 104 shared-art groups. A separate local alpha check found no empty icon. The same structural audit now runs in CI, retaining an integrity JSON explicitly marked NOT_REVIEWED for historical fidelity. The design evidence gate fails on a missing Git ref and uses the merge base for PR changes. No aesthetic certification.

## PASS 42 — XP, Vista and 7 navigation

PASS41A/B exact opt-in Composition host jobs passed; PASS41B design gate failed on missing nonvisual reason, PASS41C immediate gate passed, aggregate register repair remains open. XP Standard Buttons and Vista/7 address navigation now expose existing per-tab location history via a bounded 17-entry dropdown with checked current entry and guarded cursor travel; XP combined dropdown is an OPSIS adaptation. Tab switch rebuilds breadcrumbs after restoring listing. XP green solid arrow, Vista darker blue glossy and 7 lighter glossy authored arrow artwork; existing 8/10/11/Spectrum geometry unchanged. Sources recorded. Headless checks pending; no claim of pixel fidelity, physical shell acceptance or release.

PASS42B: dedicated compact personal-folder emblems for 16 logical pixels in XP/Vista/7, preserving existing era-specific folder bases and large artwork. The 7 personal-folder destinations remain ordinary local folders (not a fake Libraries implementation); XP Downloads is a companion extension. History menu items remain alive through click dispatch and are disposed on next open/form disposal. Fresh exact CI pending.

## PASS 43A — Windows 11 command bar

PASS42A/B exact standard CI 8/8 successful. Windows 11 companion uses a dedicated nine-action command bar instead of the generic toolbar, with original glyphs, accessible labels/high-contrast text, sort and view menus and more actions. Reuse existing guarded local browser methods and preserve profile and cancellation controls. Windows 8 and 10 remain ribbon profiles. No fake Share or cloud behavior. Headless glyph sheet and current CI pending; no native WinUI pixel fidelity or physical acceptance.

PASS43B: Windows 8 and 10 retain their genuine shared Ribbon organization, with bottom group captions, vertical separators and period-inspired File/active tab chrome, native interaction and high-contrast fallback. New headless tab comparison uses the same rendering method. Existing File/Home/View subset retained, no fictitious Share/contextual command support. No claim of exact visual fidelity.

PASS44A: both PASS43 core jobs reached historical export and failed only on unexpected PNG paths (50497329597 / 50497480204). Version the existing manifest to schema 3 and require precisely both new command sheets, exact dimensions, PNG CRC and no extras. Schema 2 retains its original strict inventory for archived artifacts. No validation bypass.


## PASS 50A — Shell Picker preview and live Start heading

The preview consumes the existing EraExplorerLayout row order instead of a common header, identifies OPSIS-only tabs and XP search, distinguishes 8.0 from the existing 8.1-inspired companion profile, illustrates 10 rail/list/tiles and 11 pins, and reserves a live heading row above 10 pinned tiles. No new shell engine, profile IDs, keyboard hook or native Windows mutation. Sources and limitations in the design register. Actual installed comparison and final visual acceptance remain open.

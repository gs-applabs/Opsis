# PASS 35A — Spectrum signature iconography

Baseline: 2864c4e. Existing ShellPicker, DesktopLauncher, OpsisFileBrowser and canonical Spectrum Start mark remain the owners. The Explorer and preview formerly redirected Opsis to 11; this is removed. 37 role entries, six sizes, separate evidence from historical artwork (which retains its exact catalog). Start quick-access icons cover OPSIS Explorer, Windows Explorer, Settings, Task View; action semantics unchanged. No native hooks, new renderer timer, copied historical assets, or settings migration.

Roadmap scope: O06, O07, O24, O26. Structural design sources registered; physical visual evaluation, CI, taskbar/window chrome and full branch reconciliation are pending. No new criterion credit. The authored palette is a proposed Spectrum signature, not a change to the canonical mark.

## PASS 36 — signature surfaces (35B–35D partial)

Shared palette and ribbon applied to the existing Start launcher and taskbar, with explicit task active marker and application icons via existing bounded loader. Separate power heading and adaptive action rail. Existing custom caption owner draws inset Spectrum button faces with hover, pressed and close states. Shell picker schematic follows the two-column layout. Six planned light/dark palette component sheets (96/144/192 DPI); caption swatches use current host theme, not a forced alternate theme. No new native hooks or settings migrations. Physical mixed-DPI, focus, tray, compositor and Linux validation remain pending. No new roadmap criterion credit.

## PASS 37 — Explorer, tray and Quick Settings

Spectrum now uses the existing bounded tray status reader, previously gated to historical profiles. Sound, network and battery launch the existing OPSIS quick settings flyout, with explicit notifications and native overflow. Flyout reads actual battery, interface availability, brightness support/value and active plan on demand. Existing audio apply/readback remains unchanged. Widget network wording avoids implying Internet access and battery validation uses shared classifier. Explorer applies the common palette and button styling. No extra timers, settings migration or native hooks. Physical layout, device availability and CI pending; no new criterion credit.

## PASS 38 — premium painted icon material and source-contract repair

PASS 36 five workflows succeeded. PASS 37 core stopped at QuickSettingsR41.test.cjs because its literal battery guard moved into HistoricalTrayStatus.BatteryPercent; updated the test to verify both the real call and shared unknown/no-battery/nonfinite/out-of-range guards, without disabling the check. Premium material at logical 32+ adds bounded painted shadow, directional multi-stop fill, clipped highlight and lighter rim; small glyphs and canonical mark preserved. Adds six dark-background icon sheets alongside six light sheets. No GPU activation, historical artwork change, native hooks or release. New CI and visual review pending.

## PASS 38B — exact caption palette evidence

Downloaded PASS 36 artifact 17301206344 (ZIP SHA-256 0c8ad547c74d29b0dc8610a66f7f37f8f774cc963d8087f1528ec7dc3f54f2bc). Independent verification: 222 icon PNG hashes/dimensions/nonempty alpha, six surface sheets, ZIP CRC. Visual inspection of light/dark 96-DPI sheets showed host-light caption faces on the dark sheet. Shared palette constructor and explicit evidence-only palette parameter fix the reproduction; normal host and high contrast paths remain unchanged. Added direct pixel checks. CI pending.

## PASS 40 — independent compact icon geometry

PASS39 four exact CI workflows passed. Original Spectrum 36 semantic roles now have independent 16-unit compact geometry for logical 16/24 (and smaller supported sizes), not a reduced premium bitmap. Canonical mark and 32+ premium geometry unchanged; historical families unchanged. Existing 222 PNG matrix retained; new 296 compact DPI samples at 96/120/144/192 and 16 comparison sheets. Deterministic rendering, uniqueness within each logical/DPI matrix, nonempty alpha and diagnostic border counts. No production release or criterion credit. Fresh CI and review pending.

## GIGA PASS 44B — Spectrum command and status surfaces

Spectrum Explorer now uses address/commands/tabs, labeled original Spectrum command glyphs and existing guarded action callbacks, sorting/view/more and bounded per-tab history. 11 keeps its existing icon-first bar and independent glyphs. Actual Spectrum taskbar uses independent colored status art driven by the existing snapshot, distinguishes unknown from known state and does not invent network signal or notification count. High contrast falls back to existing system art. Start rail narrow-width and DPI sizing improved. Six new headless command/status sheets; fresh CI and visual acceptance pending. No new polling, shell owner or production release.

PASS44C: align rail bounds assertion with narrower adaptive design and activate guarded breadcrumb path presentation in Spectrum. PASS44A core workflow 50498275043 stopped earlier at SDK2 actual worker startup (Enabled SDK2 package did not start); historical manifest verification has not yet been rerun to completion at this commit. No skipped or relaxed worker gate.

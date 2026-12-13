# OPSIS 3750: Windows 11 24H2 minimum and core priority closure

Development branch only. Product minimum build 26100 x64, including newer main builds. UBR is diagnostic, not a feature-version selector. Existing native mutation guard remains authoritative: changes in the monitored shell metadata or main build retain review; an existing hold is never cleared automatically. Same-family unchanged metadata may advance the approved fingerprint. Documented APIs and actual provider/readback checks are preferred; private ABI compatibility is never inferred from build alone. SDK target is intentionally unchanged (API compile floor, not product admission). Hosted Server 2025 is CI infrastructure, not Windows 11 desktop certification; physical client QA remains pending.

P0: close the four remaining core packages before expanding optional features:
- Start replacement: existing admitted Opsis taskbar owner and launcher; tertiary registered hotkey fallback added. Native Win key takeover remains unimplemented; do not claim completion.
- Explorer Studio 2.0: existing guarded native view/selection/tabs/commands/session owner; explicit request to reopen existing folders added; Windows controls reuse/placement. Do not equate requests to new verified tabs.
- Advanced Rainmeter conversion: original native data-only converter, static visibility style accepted when visible, unsupported hidden output rejected. No third-party executable actions or code.
- Theme Marketplace: existing fixed official catalog, review, immutable bytes, hashes and managed receipts; canonical version validation added. No automatic theme application.

P1: DeskContainers, DeskZones, DeskStrip, Workspace Profiles; PrismVeil on owned surfaces with adaptive performance/accessibility. P2: remaining module acceptance, integration and physical QA. No additional parallel engine or module IDs. All changes remain partial until their exact acceptance evidence exists. No unsupported OS startup/installer admission. Existing recovery commands retained. OPSIS 3.0 untouched.

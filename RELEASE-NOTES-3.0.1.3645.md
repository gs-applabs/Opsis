# OPSIS 3.0.1.3645 — corrective release candidate

- Supersedes unpublished 3.0.0.3630 candidate; last published stable remains 3.0.0.3625.
- News Crawler 0.31.0 integrated only; exact ABI 1.0.0.0 and single active owner.
- Family and settings activation reconcile persisted exclusions and disabled IDs, preserve unrelated preferences and existing consent gates, and navigate to the integrated tab.
- Tray opening uses captured plugin menu descriptors, avoids repeated synchronous menu enumeration and sleep-based retries, and checks current dispatch permissions on click.
- No changes to SDK2, the approved intro, or the 3.6 development branch.
- Publication blocked until exact candidate evidence and release gates are complete. Windows physical tray responsiveness is not yet certified.

- Native tray menu uses live Opsis.UI theme tokens and high-contrast fallback; safety-hold messages distinguish Safe Mode, Windows review and required restart, with direct recovery navigation. Safety admission rules remain intact.

- Setup explains the Windows compatibility review path after integrated Crawler installation; it does not automatically approve Windows changes or reset existing approvals. Installer regression verifies that the existing guard state survives unchanged.

- Performance audit: ZoneSnap preview bounds repeated compatibility-state disk reads to a 250 ms cadence during dragging; immediate runtime holds and full commit checks remain. Avoids rebuilding default layout on each visual tick and double-rendering magnetic overlays. Actual frame-time measurements remain pending.

- Fixed Opsis and Explorer hanging shortly after start: live wallpaper processes are no longer suspended. The News Crawler installed by setup no longer asks for approval again.

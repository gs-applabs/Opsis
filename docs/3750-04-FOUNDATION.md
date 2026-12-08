# 3750-04 — runtime lifecycle and resource admission

Base 1d0afe29, Core CI 48026502522 PASS including numeric installer version. Existing 3600 branches unchanged. R3 GS3-O18/O19/O20/O21 partial.
- Existing tray constructor now compensates selected actual service starts and subscriptions, using CoreStartupScope. Normal shutdown stays with existing tray owner. Program uses same shutdown on unexpected loop exit. Partial coverage; profile automation, wallpaper restore, all native/UI side effects and cooperative deadlines still require review.
- PerformanceGovernor uses existing SystemMonitorService, missing CPU/RAM do not trigger recovery; no extra sampler or process. No new GPU polling.
- Existing Composition preview respects Windows 11 x64 admission; contract documented with actual provider source identity, 0.6.1 unchanged. No certified 0.7.0 binary or new provider ABI.
- No PS7, no final release or physical AMD claim. Local Claude changes not visible.

- Adopt preallocated tray resources even during cancellation. Optional appearance/music/automation starts compensate their own partial failure; failed compensation aborts instead of leaving unknown state. Existing owner stop methods remain canonical. Added regression checks for these paths.

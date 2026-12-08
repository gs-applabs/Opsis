# 3750-07 — Security, compatibility and recovery

Base c0c21f60; Core 48033400669 and plugin 48033400455 passed. GS3-O20/O18/O22 partial.
- Existing WindowsUpdateGuard is native mutation admission authority; fresh check before Program taskbar effect and feature enable. Safe Mode, supported Windows host and process hold all required. No new registry or system-file modification.
- Tray retains compatibility isolation latch and retries failed cleanup owners only on existing cadence, never reports complete when a stop threw. Failed shutdown persists Safe Mode recovery counter; healthy marker cannot erase that in the same process.
- RecoveryHub verifies source bytes and pre-restore snapshot, uses existing AtomicFile stripe locks for exact byte replacement without changing .bak, compensates successful replacements in reverse if later replacement fails. Verifies current bytes to avoid blindly overwriting another writer. Failed compensation is surfaced and triggers Safe Mode/compatibility hold. Pre-restore snapshot remains durable; not a crash-atomic multi-file filesystem transaction, no guarantee against concurrent external writers or interrupted process.
- Actual Windows sharing violation regression on second destination, isolated profile. No fake PASS, no protected Windows writes, no PowerShell 7 or new DLL.
- No final release/AMD certification; full graph-driven shutdown, durable cross-process recovery journal and all legacy settings writers remain open.

- Recovery-aware CoreStartupScope callback is invoked once when actual compensation fails, including optional starts; wired to the existing guard/Safe Mode in host and tray. Recheck restore target under existing AtomicFile stripe immediately before rename. Keep the standalone AtomicWriteCrashHarness free of Windows-specific references by passing the owner verification callback.

- Initial 20b4cb2d CI 48034870353 failed both ExperienceSmoke runs because locked Windows rename raised UnauthorizedAccessException, not IOException. Recognize either actual filesystem failure, still require byte-exact rollback of both destinations. Add standalone atomic crash harness compilation gate; do not claim crash-atomic multi-file restore.

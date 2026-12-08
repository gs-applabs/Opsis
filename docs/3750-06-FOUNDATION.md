# 3750-06 — Ordered startup and resource budgets

Base 006ee7be; previous Core 48031227411 and Plugin 48031227343 both PASS. R3 GS3-O18/O19/O22 remain partial.
- Reuse ModuleDependencyGraph inside CoreStartupScope for the actual plugins/approval and native-only activity/containers startup groups. Validate entire group first, compensate in reverse; normal shutdown remains the existing tray owner.
- 75 s cooperative host cancellation deadline, shared with tray; explicit monotonic deadline support in scope. No forced abort of blocking native UI calls; no claim that every service has a bounded shutdown.
- Serialize settings reads/writes; migrate performance override read-modify-write to AppSettings.Update. Existing Save callers are not all migrated; no second store. Hardware profile events use existing dispatcher. Extract existing single-pending tray refresh into reusable coalescing signal, no new thread/timer.
- Actual budget consumers: wallpaper pixel limit centralized alongside FPS/render scale, custom widget refresh cadence, DeskStrip polling/animation cadence. Existing overrides respected. VM reports sample process working set, handles and cumulative CPU (last observed), not per-service CPU/RAM attribution or hard limits. No added production sampler.
- Reuse shared real executable lifecycle tests under Windows PowerShell 5.1. No UI 0.7.0 replacement, new third-party dependencies, publication or physical AMD certification.

- Custom widgets also use a cooperative 12/16/24 ms batch work budget per existing timer tick (low/balanced/high); rotate fairly across visible dynamic widgets. A single blocking update may exceed the cap, and is not forcibly interrupted. Regression tests exercise actual profile/override settings and deterministic batch fairness. Thresholds are engineering defaults, not measured physical AMD results.

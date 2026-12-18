# EPIFANEIA — Secondary DWM ownership (R4.1)

18/12/2026 — branch develop/3.6.0.3800.

- Reuses the existing WindowsAeroEffects and secondary window styler, without a new compositor.
- Secondary material ownership is reset on HandleDestroyed, even if Windows reuses the same numeric HWND. Read/write delegates reject stale form generations.
- Retains the exact previously observed backdrop; no blind write on unavailable readback, no takeover of explicit Mica/Acrylic/tabbed material, no fighting later owners, retry only while restoration remains owned.
- Adds 17 deterministic core checks for acquisition, restoration, generation reset, competing owners, readback and failed requests. Actual Windows composition and mixed-DPI acceptance pending.
- No desktop capture, foreign HWND changes, new hooks, timers or shell modifications. Original Aero refraction and desktop hover Peek remain separate open requirements.

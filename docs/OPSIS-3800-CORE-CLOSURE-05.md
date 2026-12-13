# OPSIS 3800 CORE CLOSURE 05/06

Base 2cbc7db35c988a748677dd6853b34425c2a479be. AutoTile now records actual observed move geometry, preserves retryable undo records, avoids disabling automatic tiling on a no-op undo, bounds active spans and uses resolved zone targets in automatic signatures. DeskZones publishes cloned layouts only after disk write, avoids ambiguous orphan adoption and rejects invalid geometry. Workspace profiles update only owned settings and isolate compensating operations and profile event subscribers. Container history is consumed after live reconciliation. DeskStrip reports save failures and rejects oversized groups rather than silently truncating. Audio visualizer bounds FFT bands and nonfinite gain. New deterministic checks cover geometry and audio bins.

PASS 04 final exact CI 3/3 success; intermediate failed and superseded. No verified completed Windhawk branch or PR found; no merge. No physical QA or full-module certification claimed. Existing branch only.

Follow-up connects workspace profiles to existing explicit DeskZones storage using stable display identity, preserves legacy profiles, maps imported identities through the reviewed mapping, refuses missing/ambiguous targets, and compensates zone writes on activation failure. The UI previews zone targets and binds confirmation to a digest of the saved profile and display topology. Zone storage rejects overwriting invalid primary data until recovery. New deterministic checks cover explicit absence and display mapping.

Final guard: empty/tiny AutoTile work areas do not index missing slots; legacy profiles bypass unrelated zone recovery errors, invalid/oversized zone catalog publication fails closed, oversized launch groups display a user-facing error.

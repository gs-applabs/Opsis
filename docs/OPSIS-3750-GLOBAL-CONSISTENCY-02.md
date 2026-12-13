# OPSIS 3750 — GLOBAL CONSISTENCY AUDIT 02

Baseline 55bc87af6499e25d760ce690e0e7bee5e62d4664; prior push workflows 49116251966, 49116252240 and 49116252018 all completed successfully. Repository tree: 1,012 tracked blobs, not an exhaustive semantic inspection.

## Confirmed defects and changes
- AutoTile temporary span previously persisted AutoTileEnabled=false and could leave it disabled after process exit, or overwrite subsequent user preference when restored. Span now suspends automatic moves in memory, drops stale owner/geometry records on automatic evaluation and clears previous layout signature on span/restore. Manual tiling and safety gates unchanged. Native geometry and lifetime acceptance still pending.
- Failed Last Session startup restoration (false result or exception) previously permitted exit save to overwrite existing recovery data. Preserve existing profile for the remainder of that session and log failure.
- Internal workspace profile cleanup previously swallowed failures and removed only the primary; now removes backup first, rejects reparse paths and reports failure to the existing log.
- Both explicit workspace restore UI handlers now display failure rather than silently doing nothing after confirmation.

Regression smoke additions cover startup restore success/false/exception and automatic-span admission. Physical Windows behavior and exact new CI not yet verified. No complete audit of remaining empty catches, obsolete settings, dead controls or duplicate owners claimed. No 3.0 changes; no new roadmap credit or full module certification.

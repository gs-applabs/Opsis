# 3750-08 — Shell authority and recovery journal

Base 4fefeaf1; Core 48035297739 passed; plugin 48035297688 initially in progress. R3 GS3-O18/O20/O22 and shell authority partial.
- Existing Windows shell remains running: companion overlay, not explorer.exe replacement. ShellAuthorityManager centralizes overlay admission, existing collision resolver, dock priority and explicit preference transition.
- Durable pending/committed/rolled-back taskbar preference journal in RecoveryHub, exact readback, failure compensation. Interrupted/invalid intent blocks overlay after restart; explicit selection resolves a valid pending journal. No automatic rewrite of preferences after crash. Journal is latest transition record, not full history or a general multi-file crash journal.
- Existing taskbar timer observes native tray HWND/PID generation; clears stale forms/previews, yields while tray absent, rechecks compatibility before re-admission. No Explorer process kill/start, no new polling timer. Actual forced Explorer restart validation still open.
- DeskStrip now respects compatibility hold; startup orders dock before overlay using existing dependency graph. No protected files, new DLL, PowerShell 7 or publication.
- Isolated journal tests; actual shell VM and physical multimonitor acceptance still required. Claude Code uncommitted changes not accessible.

- Fail closed on inaccessible/malformed/missing-field journal, distinguish missing file from read denial. Invalidate admission before journal writes; a failed persistence cannot reuse an earlier committed cache. Real isolated preference commit resolves Pending explicitly; simulated HWND/PID generation loss and failed-release retry exercise actual authority code. Session transitions use existing batch to stop overlay before changing dock reservations, then re-admit; no claim of real Explorer process restart yet.

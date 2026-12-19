# PASS 48 — OPSIS Spectrum 3.6.0.3800 | Claude handoff

This is a review snapshot, not a second roadmap. Authority: central R4.1 TASKS.json; source-specific criterion routing: docs/R41-P39-CRITERIA-CROSSWALK.json. Development branch only; no release or promotion. Tested predecessor: `48b058a67b4c2b1f77818425228d6c075e757734`. All four PASS47D workflows passed, including actual executable startup, installer upgrade/rollback, plugin shared UI load and design gate. The physical contract and some physical payload steps were skipped. New handoff changes require their own exact validation.

## Reproduce the review

In a clean checkout of develop/3.6.0.3800, pin the exact commit you are testing, record git status and HEAD, and do not edit the stable branch. Run `python tools/build_source_handoff.py --ref HEAD --output ../Opsis-3.6.0.3800-review.zip` for the source-only review package and SHA256 sidecar; wallpaper media are intentionally excluded. For a full tracked source copy use `git archive --format=zip -o ../Opsis-3.6.0.3800-full.zip HEAD`; verify the resulting archive and separately restore any external/LFS assets from their approved sources. Neither ZIP is an installer. The historical 3600 workflow remains pinned to its historical scope; do not mistake its artifact names for current candidate artifacts.

## Evidence and acceptance order

1. Read the [snapshot](P48-EVIDENCE.json), central TASKS and P39 crosswalk. Keep historical 29 verified + 6 implemented / 87; do not award new criterion credit for generic CI.
2. Verify exact source and dependency SHA256, including existing OPSIS.UI 0.7.0 pin; retain the pin unless the canonical producer is separately verified. Re-run all four existing workflows for final source. Retain all failures and skipped steps.
3. Reconcile P47 historical ledger by feature and exact blob; inspect live refs and PRs before edits. Main is not a release target in this pass. Do not copy entire historical trees or restore keyboard hooks.
4. Review actual exported historical/Spectrum artwork from PASS47D core artifact IDs in snapshot. Validate per-era icons, buttons, window controls, Start, Explorer, Quick Settings and the approved R7 MP4 identity. Tracked asset inventory is not proof of approval or visual fidelity.
5. On real Windows 11 validate Excel, Word and Outlook shortcuts including customized shortcuts with OPSIS hidden/tray/minimized and after upgrade. No new process-global keyboard capture. Test signed Windhawk 1.7.3 and 2.0 beta independently, native owner conflicts, GPU/HDR/device loss, mixed DPI, accessibility and shell recovery.
6. Measure CPU/RAM/GPU with identical workloads against recorded baseline, report distributions and 1h/24h stress. Run actual repair, repeat repair, interruption, rollback, profile retention and uninstall; distinguish tested upgrade evidence from full repair acceptance. Report exact runner, commit, job, artifact, result and limitations for each criterion. Block release until all mandatory gates and owner approval.

## Scope limits

No physical test, new artwork production, semantic branch closure, full archive generation, new resource measurement or production release was performed by this handoff. Existing historical artifacts must be retained. No duplicate engines, no third-party artwork substitution, no forced merges or deletions.

# 3750-01 — Core foundation (development, not certified)

Master roadmap R3 IDs: GS2-O01, GS3-O16, partial GS3-O18.
Base 3600: 4a1a7f755d3e90d82466dde7967a0757ff824d44.
Baseline remediation candidate: a746debb8f269860ca75633e8e30a9ccb926f581; strict VM audit pending at branch creation. This 3750 branch is isolated development, not a certified baseline or release.

- Extend the existing OpsisModCore catalog, no second registry or new runtime owner.
- Pure dependency graph + validated activation plan (does not start modules); next lifecycle work must bind existing service owners.
- Preserve RuntimeSessionPolicy, AppSettings/AtomicFile, HardwareProfileService/PerformanceProfile, SafeModeService, WindowsUpdateGuard, PluginHost and ABI pins. No change to production shell or plugin behavior.
- Opsis.UI 0.6.1 remains pinned; 0.7.0 shell extensions independently developed and admitted only after certification.
- New CI uses Windows PowerShell 5.1; no local PowerShell 7 or paid APIs required.
- No release/installer publishing. U142 also failed because full evidence incomplete; keep physical/assets/add-on/final approval gates open.
- Claude integration head includes e7478214 and 32892aa8 by ancestry. PRs #57/#58/#59 and QA endurance branch have diverged; reconcile patch-by-patch, do not blindly merge. Uncommitted Claude Code work cannot be inspected here.

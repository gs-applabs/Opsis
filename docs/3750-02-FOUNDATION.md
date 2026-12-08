# 3750-02 — dependency and platform foundation

R3: GS3-O17 partial, GS3-O18 partial, GS2-O01 specific baseline VM failure resolved.
Base 3750-01: 396c53854cd2ae9afac01b5c7e1df49df6f31022.
Baseline a746debb strict VM run 47826994882 and plugin run 47827494860 passed. Core run 47827207031 passed. No final 3600 release certification; U142, physical and asset gates remain.
- Extend existing DependencyManagerService; external packages optional; reject stale WebView2 registration and require post-install detection.
- Existing build UI pin and contract.sha256 remain authoritative. CI inventories lib DLLs, checks source and published pinned bytes. Other hashes are observations, not certification.
- WindowsPlatformCapabilities provides build checks used by existing module registry and feature switcher; native guards and provider checks remain authoritative.
- Existing tray ApplySessionMask uses CoreReconcileBatch for fault isolation and retry tracking, preserving service ownership and order. Full startup/shutdown orchestration is not migrated.
- No new third-party dependencies, PowerShell 7 or new UI requirements. 0.6.1 unchanged.
- Uncommitted Claude Code work unavailable. No merges or publication.

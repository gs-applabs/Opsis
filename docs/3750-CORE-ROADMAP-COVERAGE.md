# OPSIS 3.6.0.3750 — core completion obligations

The canonical user-approved coverage registry is maintained in the central MASTER ROADMAP R3:
https://github.com/gs-applabs/gs-applabs/blob/main/docs/roadmap/OPSIS-3750-CORE-COVERAGE.json

Initial audited registry revision:
https://github.com/gs-applabs/gs-applabs/blob/478df06bb1040c7a4df4fb0945f8c94374a2f426/docs/roadmap/OPSIS-3750-CORE-COVERAGE.json

## Scope and ownership

The maintenance 3.0 catalog and the 3750 catalog contain identical 48 module definitions at the audited commits. Four are marked Planned; the other 44 declare a native implementation, which is not proof of complete feature scope or acceptance. The central registry assigns each ID exactly one existing R3 package owner and records existing source paths, acceptance obligations and non-counting supporting dependencies. No duplicate package, engine, implementation, weight or progress claim is authorized.

Mandatory 3750 delivery scope:
- Full custom Windows Start replacement, using existing Start Studio and ShellAuthorityManager, with supported invocation, exclusive owner handoff and native fallback. Unsafe or unsupported builds remain explicitly blocked.
- Explorer Studio 2.0 extensions, extending existing Explorer native tab, command, session and recovery owners.
- Online Theme Marketplace, extending the existing unified Gallery and theme bundle engine, using declarative trusted content and transactional recovery.
- Advanced Rainmeter-format conversion, extending the existing OpsisRainmeterSkinImporter and rendering native widgets; no Rainmeter runtime, DLL, Lua or arbitrary command execution.

All 44 native-declared modules also have explicit completion and acceptance obligations in the canonical registry. Historical P3–P5 gaps must be reconciled against current implementation rather than copied as stale claims.

## Execution

Read the current central registry before editing these modules. Work in develop/3.6.0.3750 only. Reuse existing owners and safety mechanisms. Do not edit the 3.0 maintenance branch. Keep unimplemented modules unavailable; do not flip HasNativeImplementation or remove Planned labels without actual implementation and evidence. Distinguish partial foundation, implemented and verified in evidence. Preserve the existing R3 package/criterion denominator and all original acceptance gates. Final verification must include exact source and applicable Windows runtime tests. No PowerShell 7 requirement.

This is a documentation-only planning reconciliation; no product behavior has been changed or certified.

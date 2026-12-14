# OPSIS 3800 — scoped Claude 3.3 transfer, 2026-12-14

Baseline: 2e349a04c93c082ce67e3b0f7b07e3706d2b73a2 (three successful Windows/core/compatibility workflows 49166148338, 49166148335, 49166148386). Canonical 3800 ref is fast-forwarded from dd9f9b04ee74128feceab56cb8e37d6d448ad16d, preserving all 17 intervening commits from the 3750-named branch whose Version.props is 3.6.0.3800.

Transferred the shared wallpaper reactivation fix from Claude commit 708bc3d2404f489c4792f3cb6fb52b4852a3708a: detect disposed wallpaper windows and use the existing bounded generation rebuild. Ported the independent startup uninstall fix from 017f415efae77ec54a88ec7c7b62547628605911; exact existing StartupTask.TaskName and Run-key name match. Existing screensaver rollback and other installer guards preserved. Build/runtime/installer certification pending.

3.3 audit head 5e0a0cbd85fdd9535692baf0175e2e7f35b65919 diverges (175 ahead, 222 behind relative to baseline). New native ShellEngine, ClassicStartMenu, EraExperience and audit components are absent in 3800 and require coordinated port into existing shell authority and recovery owners; do not copy wholesale. Latest full audit 49231696497 failed on Dynamic Accent with missing selected local wallpaper/weather mode; run 49238581007 was still running. No weakening of audit, no version/platform change, no release.

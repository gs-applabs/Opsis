# OPSIS U51 – Evidence gates for G groups at or above 90% (U50 baseline)

Source: `b63405686fbebc17c574acf7bd5c87a38b335c78`. The following are engineering estimates, not test-derived completion percentages: G01 98%, G07 99%, G08 99%, G11 93%, G13 95%, G15 97%, G18 92%, G23 97%.

## Exact-SHA evidence confirmed

All five U50 workflows reported **completed/success** on the exact source SHA:

| Workflow | Run | Evidence class |
|---|---:|---|
| Integration | 47088699698 | Build, experience/shell and executable checks |
| SDK2 worker | 47088699707 | Scoped Windows worker tests |
| RC UI VM audit | 47088699685 | VM UI smoke, not physical visual signoff |
| Native Containers recovery | 47088699746 | Native migration/recovery functional VM checks |
| Installer E2E | 47088699724 | Two Windows VM installer matrices; not an original production user's retirement |

## Conditions preventing invented 100% labels

| Group | U50 score | Non-negotiable remaining gate |
|---|---:|---|
| G01 | 98% | Actual icon/cursor refresh, animated pointer visuals, and restore on an approved Windows desktop |
| G07 | 99% | Complete owner/ungated-service audit and full/custom/native-only transitions; measured bounded shutdown/idle acceptance |
| G08 | 99% | Real legacy retirement/backup recovery and native settings/container parity; no destructive automatic removal |
| G11 | 93% | SDK2 dependency/provider integration and real feed/compatibility acceptance; no OS sandbox claim |
| G13 | 95% | Multi-theme, secondary-window, DPI, dropdown, focus and brand visual review |
| G15 | 97% | Actual screensaver configure/embedded/fullscreen behavior plus lock screen/UAC/restore on approved Windows setup |
| G18 | 92% | Capability-boundary/security analysis and end-to-end isolated worker/provider acceptance; avoid claiming an OS-enforced sandbox |
| G23 | 97% | Approved production installer, 2.4.6+ transition/rollback, external assets preservation, physical signoff, remaining G22 release gates |

## Closure policy

1. A VM green check only closes the test scope it exercised. Real Windows desktop visual/hardware testing is recorded separately, using existing `tools/record-physical-acceptance.bat` for G01/G15.
2. The U50 installer refuses to overwrite a registered protected legacy installation. Do not silently unblock or delete `OpsisContainers.exe`, personal data, untracked content, or any Registry key to create a passing test.
3. Keep the existing roadmap as sole status owner. The 90%+ groups above remain **open** until exact evidence satisfies each group's gate. Do not change their percentage based on this documentation alone.
4. G22 remains the single cross-feature final physical/performance/release gate. No production release authorized by this audit.
5. For actual original-user migration, use only the reviewed `docs/NATIVE-CONTAINERS-CLEAN-INSTALL-EL.md` procedure after release approval and an independent external backup.

This file is a scoped evidence acceptance aid, **not** a second active roadmap.

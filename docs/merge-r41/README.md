# R4.1 MERGE 03H — consolidated ancestry and unresolved semantic queue

Scope: all 25 outstanding refs of the exact 161-branch inventory. Previous candidate ca40f730f9e5083a8fd17f4f19e7ca83ae1032ce. Complete ancestry enumeration returned 1,892 reachable commits and 136/161 refs, 25 outside. All named tips are retained as additional merge parents. This is a history consolidation candidate, NOT a declaration that all incoming features are semantically integrated. No release, no main promotion, no branch deletion. Every outstanding path remains tracked even after Git ancestry is merged; never use ahead=0 alone to close it.

## Active source changes
- Restore R87 bounded video recovery controller and original 14 Node tests; adapt the current WebView wallpaper host without reverting its newer weather, scene, audio or refresh policy. Stop overlapping transitions and automatic retry loops, cancel on pause/mode switch, preserve same URI position, bounded loading and playback. Added host source regression. Real Windows playback and desktop upgrade trial still pending; the old session-only trial API and probe are not enabled.
- Recover exact approval manifest and README for ten Weather 061–070 videos (2026-12-08). The actual approved bytes and local updater were not uploaded to GitHub according to that manifest. Do not revive rejected prior media or publish without exact SHA256 and Windows acceptance. Other collections unchanged.
- Recover three Cinematic historical evidence documents R108/R110/R114. No old rendering workflows or installers activated.

## Exact inventories
Each branch has a JSON ledger under docs/merge-r41/remaining. For 24 refs, compare exact recursive base and incoming blobs against the previous candidate; seasonal comparison returned 422, so its ledger is an exact incoming snapshot instead (not a three-way diff). Paths marked pending require semantic review, not necessarily a conflict or missing feature. Rows may overlap across ancestry groups; do not sum them as unique files. The incoming Git objects remain directly accessible by SHA. Later work must resolve pending rows before calling functional convergence complete. Historical deleted paths not replayed. Keep version 3800, current trust/ABI gates, signed/hash-checked artifacts, and approved visual assets.

| Branch | Original tip | Ledger |
|---|---|---|
| 2.6.0-beta | 21ffd696b16871788075567895c83b16b60deef2 | [JSON](remaining/2.6.0-beta.json) |
| authoring/seasonal-source-recovery-r7 | 44255f8cc1f5b1e17ae19a320174c7e9c700abef | [JSON](remaining/authoring__seasonal-source-recovery-r7.json) |
| authoring/spectrum-intro-app-variants | d504ca934895864ebf3038ae00717dfdc5a919dd | [JSON](remaining/authoring__spectrum-intro-app-variants.json) |
| cinematic/r87-video-recovery | 64a3f7bebab16e2672ad9257281e24507d5177ea | [JSON](remaining/cinematic__r87-video-recovery.json) |
| claude/3620-dark-installer | d2212b7f6981036c1c9a10d5cde0ae3b53debef1 | [JSON](remaining/claude__3620-dark-installer.json) |
| claude/3620-splash | 340465f088af108d43f6fa1c4c78e897d20a5083 | [JSON](remaining/claude__3620-splash.json) |
| delivery/3645-certified-rc1 | 9526df8ee4d053b4e42ff6c0fc22eb62212ca2da | [JSON](remaining/delivery__3645-certified-rc1.json) |
| feat/athens-weather-europe-addon-split | c55e405ce30b2dbed6a0f51ead42ef0f04f2813c | [JSON](remaining/feat__athens-weather-europe-addon-split.json) |
| feat/europe-photo-acquisition-r17 | 5c1aefb4f587df83bb2b43a9a5ddd3ce1a76ca07 | [JSON](remaining/feat__europe-photo-acquisition-r17.json) |
| feat/europe-photo-installer-r24 | e72ee5877526c03ead97ce8bbdd098fe41b49838 | [JSON](remaining/feat__europe-photo-installer-r24.json) |
| feat/3.0.0.3200-integration | 25f90e7219743b80ee852a3ced9e1054b06f1c7f | [JSON](remaining/feat__3.0.0.3200-integration.json) |
| feat/3600-claude-integration | 8a403880d57c6197fe08cf9ce204927d1711068f | [JSON](remaining/feat__3600-claude-integration.json) |
| fix/rc3-user-acceptance | f4b62613f167a3f46315ca9dd25689f108dfa01c | [JSON](remaining/fix__rc3-user-acceptance.json) |
| fix/3.0.0.3630-crawler-current-only | c781e8db47a51131b1c9b89425425362e1a598b0 | [JSON](remaining/fix__3.0.0.3630-crawler-current-only.json) |
| fix/3.0.1.3645-crawler-tray | e9a95ead9b0f088e4e20d019809abf9779fd1a02 | [JSON](remaining/fix__3.0.1.3645-crawler-tray.json) |
| fix/3600-about-updates-20261209 | 84a653fecb8c6969f9c3f663876284edd5e8087d | [JSON](remaining/fix__3600-about-updates-20261209.json) |
| integration/r28-on-3.0-mine | cbec5b952f8e7f88124e9e66d5cc9ec7af3c3da1 | [JSON](remaining/integration__r28-on-3.0-mine.json) |
| integration/3.0-claude-r2 | bae598577d4f561352dec0974d4a99f274b1ae6d | [JSON](remaining/integration__3.0-claude-r2.json) |
| patch/3.0.0.3200-appearance | 0173a75a766c055fed13fef684d4f1653f2450af | [JSON](remaining/patch__3.0.0.3200-appearance.json) |
| qa/intro-r5-spectrum-ending-only | 3ce5eca1161926f49f3433e7ee7375b2b0d5af3f | [JSON](remaining/qa__intro-r5-spectrum-ending-only.json) |
| qa/3645-plugin-compatibility | d5d571e26d507a5ec9a51f8443064d09ff4e2c6c | [JSON](remaining/qa__3645-plugin-compatibility.json) |
| rc3.0-base | 2a2b1317f6405eeda9aca721c52671d1e944d138 | [JSON](remaining/rc3.0-base.json) |
| recovery/wallpapers-addon-1.3.0 | 194be61215aa558602e3a8db88c56e8031652400 | [JSON](remaining/recovery__wallpapers-addon-1.3.0.json) |
| test/appearance-audit | 5e0a0cbd85fdd9535692baf0175e2e7f35b65919 | [JSON](remaining/test__appearance-audit.json) |
| test/3600-container-recovery-gate | 2317e06e27ae80f2cf6365a9fee65d4ffb37ee64 | [JSON](remaining/test__3600-container-recovery-gate.json) |

## GIGA 47C — exact current-tree recheck

Compared all 25 historical ledgers against the nontruncated current tree `dc395d352e8eea2d25d17ba6fe523a0badae3045`. All 25 original tips remain unchanged in current refs; current ref inventory 162. 3716 ledger rows (overlap across branches): 1169 identical, 1274 divergent, 1107 absent, 166 incoming-deletion rows. 0 previously pending rows became exact incoming-blob matches. This is an updated reconciliation queue, not proof of missing features or semantic acceptance. No branch replay, deletion, or production promotion. Exact per-branch counts and current refs: [P47 reconciliation](P47-CURRENT-RECONCILIATION.json).

## Session 01B — current named-ref ancestry (2026-12-21)

Compared 161 named non-archive refs against candidate `d52d264b91441294c75eecca8751b7dae9b8a209`, excluding the candidate itself and archive/3.0.0.3200-rc-7a055f1. 160 had zero incoming commits; fix/media-suite-icon had three incoming commits, but its actual icon Git blob fc93d91e2a35d9290019461106875e1c95c50215 and SOURCES.json content already match the candidate, and the same design entry exists with newer validation wording. Do not replay older branding metadata. This confirms named-ref ancestry coverage, not semantic feature closure. All prior pending ledger rows remain open until individually assessed; no full visual, physical or release certification.


## R5 continuity checkpoint — 2026-12-21 (after PASS 97)

Sole active authority: central R5 MASTER/TASKS, not this evidence ledger. Read root AGENTS.md first. The owner requires Delta Only and actual visual improvements, not repeated ancestry scans or pointer-only completion. Resume on current head of roadmap/r41-5-spectrum-brand; compare any newer parallel commits. Prior exact history work must not be redone:

| Pass | Exact source / evidence | Disposition |
|---|---|---|
| 94 | [873889e](https://github.com/gs-applabs/Opsis/commit/873889ec2f9f90d9f65b88826e29df0eb141283b), [ancestry](R5-P94-BRANCH-ANCESTRY.json), [f6eade1](https://github.com/gs-applabs/Opsis/commit/f6eade183ce12877d8f16e92d972911efc8d6293), [semantic recheck](R5-P94-SEMANTIC-RECHECK.json) | 163/163 recorded tips reachable; 25 historical ledgers rechecked, rc3.0-base diagnostic scope reconciled; remaining semantic gaps only. |
| 95 | [506631c](https://github.com/gs-applabs/Opsis/commit/506631c9a9bf026e591cd450aae39629d1bcb374), run 50807049175 | Recovered R114 inventory code and nine tests, integrated current Windows workflow. Initial inventory 266/267; failure retained. Do not recover again. |
| 96 | [f41c702](https://github.com/gs-applabs/Opsis/commit/f41c702670f62ef45c9ee68940c9bb8a4c36e029), [50808020998](https://github.com/gs-applabs/Opsis/actions/runs/50808020998) | Exact capability marker fix and four additional tests; workflow PASS. |
| 97 | [6304996](https://github.com/gs-applabs/Opsis/commit/6304996925d0d1d8c124fed24ad2a953bedaadf7), [50808924931](https://github.com/gs-applabs/Opsis/actions/runs/50808924931), [50808924788](https://github.com/gs-applabs/Opsis/actions/runs/50808924788) | Aurora/Dunes/Tide local pointer response, both exact workflows succeeded; Windows inventory, WebView and candidate texture tests passed. Six scenes with specialized interaction, not six completed artwork rebuilds. |

Next verified work scope: actual visual quality improvements to existing Red Canyon and Firefly Hollow in their current renderer, using prior design/asset sources and actual before/after evidence; verify Cinder Pines identity without renaming Winter Pines. No repeated broad archaeology. Do not claim production art, physical GPU, complete 24 new packs, installer or full semantic parity. Maintain all prior weather, gallery, shell, branding and accessibility commitments. Design records for P94 and P97 were omitted at original execution; retrospective factual records are appended and the existing design gate is activated on the active lane. This cannot retroactively prove pre-change design research or aesthetics.

<!-- R5-CONTINUITY {"id":"R5-GOV-CONTINUITY-V2-DEV","baseline":"9a5bea590cc71639f9f5f4aa2182423eb2438fa6","requirements":["R45-GOV-01","R45-GOV-04"],"existing":"V1 reusable check 9ea53a9ea823db4dfe0fdef574ff30402bc99c8e; validated V2 c29935ac59491fa303cf9ad36843440a22bdcaed, central run 50835892359 (30 regression cases, both jobs PASS).","delta":"Change only the existing reusable workflow pin to V2; record this exact governance delta in the existing journal.","paths":[".github/workflows/r5-continuity.yml"],"preserve":["Existing application source and branch history","All prior approved requirements, assets and local journals","Native CI, editorial, design and release gates"],"design":"Nonvisual governance-only change; no application or artwork modifications.","tests":"Central V2 30/30 PASS; exact repository invocation pending.","limitations":"Structural validation only; no branch protection or application certification."} -->

## R5 P98 — artwork refinement, no duplicate archaeology

Baseline ded4dae4296f96e061628bf9d2b8b65c921cd315. Red Canyon and Firefly Hollow source refinement and native-resolution capture added in existing owners. See WALLPAPER_API.md and design register. Exact CI and visual review pending. All earlier evidence preserved.

<!-- R5-CONTINUITY {"id":"R5-P98-EXISTING-CANYON-FIREFLY-ART","baseline":"ded4dae4296f96e061628bf9d2b8b65c921cd315","requirements":["OPS-03","CINEMATIC","Opsis-O24"],"existing":"Exact current shader and catalog: ded4dae4296f96e061628bf9d2b8b65c921cd315; P97 layered interaction already implemented and verified. Prior CI 50838339208 passed; current canyon strata and firefly ground layers present but visual refinement still outstanding.","delta":"Refine two existing procedural artworks (not new scene packs), add material/lighting/vegetation and actual fixed-time native-resolution comparison capture using existing WebView smoke workflow.","paths":["src/Widgets/wallpaper/studio-landscapes.js","tests/WallpaperPointerMotion.test.cjs","tests/weather-spatial/Program.cs",".github/workflows/weather-spatial.yml","docs/design-reference-register.json","docs/WALLPAPER_API.md","docs/merge-r41/README.md"],"preserve":["30 existing scene IDs and posters","Six scene-specific pointer routes and neutral/fallback behavior","Existing Weather renderer, resource lifecycle, all other scene code, R7 and approved exclusions","No Cinder Pines rename or new engine","Existing design register and CI gates"],"design":"See append-only R5-P98-CANYON-FIREFLY-ART-REFINEMENT entry: NPS geology/firefly research, original shader art, before/after capture in existing renderer.","tests":"Prior current candidate CI PASS; new exact source test and 2K/4K PNG render evidence pending.","limitations":"Two scoped artwork code changes, not visual approval or full 01–030/24-new-pack closure; physical GPU/installer pending."} -->

## R5 P98B — fix actual comparison harness compilation failure

### R5 P98B — evidence harness compile correction

P98 source `235514365162a2189501d3c5dd8b8b1d76068345`: both Windows weather builds, publishes and 267/267 exact wallpaper inventory passed. The new comparison harness failed compilation (CS1525, CS1073, CS1012 at the raw JavaScript literal); ILW render jobs 2/2 succeeded but decode jobs 0/4 due to that same shared harness compile error. No remaster images were captured. The design and continuity gates passed. Fix only test plumbing: ordinary raw JavaScript function with separately serialized options, bounded complete PNG chunk transport, required frame counts, exact predecessor archive blob verification, early harness compilation and no duplicate harness build. All shipping shader source and fallback assets unchanged. New exact CI pending. No visual or physical acceptance inferred.

<!-- R5-CONTINUITY {"id":"R5-P98B-COMPARISON-COMPILE-FIX","baseline":"235514365162a2189501d3c5dd8b8b1d76068345","requirements":["OPS-03","CINEMATIC","Opsis-O24"],"existing":"Weather 50841824465 both Windows product build/publish and 267/267 payload passed; WebViewSmoke.csproj compile failed CS1525/CS1073/CS1012 at Program.cs 466–472. ILW 50841824379 2/2 texture renders, 0/4 decode jobs due to same compilation failure. Design 50841824350 and continuity 50841825091 succeeded.","delta":"Fix C# raw JS argument passing using JSON; ensure byte-exact baseline and complete bounded PNG readback; compile test harness early and reuse its build.","paths":["tests/weather-spatial/Program.cs",".github/workflows/weather-spatial.yml","docs/design-reference-register.json","docs/WALLPAPER_API.md","docs/merge-r41/README.md"],"preserve":["P98 Canyon/Firefly shipping shaders byte-identical","Existing 30 scene IDs and fallback posters","All existing WebView interaction, inventory, texture checks and exact source evidence","No new engine, release, or repeated branch archaeology"],"design":"Nonvisual evidence harness correction, append-only register R5-P98B-CAPTURE-HARNESS-COMPILE.","tests":"Exact failed compile log inspected, existing successful steps preserved; new hosted CI pending.","limitations":"No remaster frame captured on prior failed run; aesthetic, physical GPU, installer and full pack acceptance still open."} -->

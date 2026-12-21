# OPSIS Spectrum — existing local wallpaper author API (R4.1 candidate)

This is the current implementation map, not a second API, new engine or certification. Historical sources: [ENGINE_ROADMAP.md (25 Oct 2026)](https://github.com/gs-applabs/Opsis/blob/3b59a2dd7baa49aa7e5ad3a9a9f70ea1a194445e/docs/ENGINE_ROADMAP.md), [WALLPAPER_API.md (2.2.0)](https://github.com/gs-applabs/Opsis/blob/3b59a2dd7baa49aa7e5ad3a9a9f70ea1a194445e/docs/WALLPAPER_API.md), [MotionDesk master proposals](https://github.com/gs-applabs/Opsis/blob/3b59a2dd7baa49aa7e5ad3a9a9f70ea1a194445e/MOTIONDESK_MASTER_PROPOSALS_AND_ROADMAP.md). Reuse original MIT implementation; Sucrose GPL-3 source was reference only. The old version/queue/installation instructions are historical.

## Local package contract

A local index.html, its sibling opsis-wallpaper.json and relative JS/CSS/media/poster files can be imported/exported by the existing WallpaperPackages owner. Limits: 4,000 entries, 400 MiB unpacked and 512 MiB archive; archive path and reparse safety checks remain. Gallery discovery currently requires the existing collection and valid unique ID plus poster. Imported packages remain executable web content, not inherently trusted. No new manifest schema or external dependencies introduced here.

WebM video is a valid local asset; a fixed video is not interactive. Use local HTML/WebGL for actual cursor-driven layers and the host's existing pause/quality policy. No assumption of AV1/alpha decoding or finished 24-pack production. The existing native Studio engine has a separate trusted message route; local pages never receive studio-pointer.

## Message contract (v1 retained)

Listen to window message events from parent; check event.source === parent and data.opsis === true. On hello/version 1 subscribe once:
```js
window.addEventListener('message', e => {
  if(e.source!==parent || e.data?.opsis!==true)return;
  if(e.data.type==='hello')parent.postMessage({opsis:'subscribe',audio:false,gpu:false,pointer:true},'*');
  if(e.data.type==='pointer'){
    // use only when overDesktop; neutral/recenter otherwise
    const {x,y,left,right,overDesktop}=e.data;
  }
});
```
| Type | Existing meaning |
|---|---|
| hello | version 1; subscribe again after reload |
| props | typed values from the existing per-wallpaper settings manifest |
| pointer | normalized 0..1 on this monitor, left/right buttons, overDesktop; up to ~30 Hz only on change |
| audio | 24 bounded spectrum bands, requested by subscription |
| system | existing CPU/RAM/network/disks/battery snapshot; GPU optional |

The parent serializes subscription updates, resets the previous frame before new hello, rejects stale props, suppresses data during pause, and does not forward data to remote web pages. This revision does not broaden trust, expose native objects to page code, inject clicks or add an input sampler. Existing Signature-specific host-policy and pause acknowledgement remain limited to the admitted Signature path, not a generic promise for all packages. Ordinary local pages unload on pause/reduced motion under current policy.

## Historical reconciliation, current candidate 141d4d3

- Four historical core source documents and nine successful targeted branch tree inspections in the follow-up (six initial encoded-ref requests failed and were retried by SHA), plus the earlier candidate/main/handoff trees; older 2.6.0-beta and review/wallpapers-100-addon-r19-handoff preserve the original engine docs. Main and later integration lines retain ROADMAP-100-EL or successor coverage records. Prior 161/161 active branch history reconciliation does not establish semantic parity. Library search returned weather patch/preview material but no additional matching original engine plan. Not an exhaustive read of every historical file or commit.
- Current owners verified: WallpaperWindow/WallpaperBridge (one pointer and data pump per visible screen), WallpaperManifest, WallpaperPackages, WallpaperGalleryCatalog, AppActivity, AppSettings, WebView2Support, OtherAudioDetector, DiscordPresence, MediaSource, existing WebM conversion in R41 merge 03C, existing Studio scenes and Signature sample. Pause/fullscreen/lock/RDP/battery/screensaver/high-load code exists; no physical certification inferred.
- **ProcessFreezer deliberately removed**, not a merge omission to recover. [Exact reliability merge 8d4c1f9](https://github.com/gs-applabs/Opsis/commit/8d4c1f935e60fb9a68a7ab9ff71baa459a432cb0) deleted the class and records that suspending the shared WebView2 process tree could freeze OPSIS and Explorer. Current safe path is JS pause and WebView2 TrySuspendAsync only when hidden; WallpaperHeavyPause survives solely for settings compatibility. Do not restore NtSuspendProcess or claim zero CPU/GPU.
- Historical [ApplicationWallpaper.cs](https://github.com/gs-applabs/Opsis/blob/3b59a2dd7baa49aa7e5ad3a9a9f70ea1a194445e/src/Widgets/ApplicationWallpaper.cs) was read and is absent from the current tree. Exact retirement rationale not established. External executable embedding is a separate security/lifecycle/ownership review, not needed for hybrid WebM/HTML; no automatic recovery of arbitrary process launch. Separate renderer process and optional libmpv still require the historical owner approval and review. Historical per-monitor independent freeze and focus-pause TODOs remain separate.
- Existing ILW-02/03 source 141d4d3 passed Windows 2022 and 2025 published WebView2 fixed-time comparisons (run 50767993404), 26 build warnings, zero errors on each. Synthetic input with software WebGL is not native mouse/GPU acceptance.
- This pass fixes local subscription lifecycle and archives the usable current API contract, not all historical requirements or new media. Exact new tests and actual native interactive acceptance pending. Use the existing ILW registry, not a parallel roadmap.

### Signature Glass mouse response

The existing sample `wallpapers/samples/opsis-glass-signature` uses the ordinary v1 pointer subscription, while retaining its pre-existing Signature host-policy handshake. Its manifest now exposes pointerStrength (0–1, default 0.65). Smoothed cursor illumination is clipped to the original reflection mask; bounded displacement is restricted to peripheral ribbons and the reflection plane. Both original WebGL and Canvas2D backends are retained. The emblem and the authored scene, mask and posters are byte-identical. Disabled, paused, reduced-motion and static states reset the response and retire the subscription. The existing renderAt author/evidence API freezes a fixed-time frame with the last input, then stops the subscription until resumed. No additional poller, video layer, asset or native hook. Exact Windows pixel comparisons are pending for this source increment.

### Native Studio Tide optional WebM texture (ILW-04B)

The existing Studio Tide scene, catalog ID, renderer and video recovery owner are retained. The host admits only the fixed bundled `widgets/wallpaper/gallery/motion/tide.webm` path if present and within 100 MiB, rejecting reparse paths. The current two video elements are reused; the source is looped, muted, visually hidden and uploaded into the existing unused photo texture slot in Tide. The shader blends its luminance only below the horizon; cursor-local ripples remain live at fixed video and animation time. Decoder and texture are bounded (up to 3840×2160 and device limit), no new timer or renderer. Low Power, Battery, pause, reduced motion and scene changes release the decoder. Missing/failed media leaves the original procedural scene; an unavailable GPU retains the existing poster. No approved Tide WebM is currently tracked. The WebView smoke creates a small original diagnostic WebM at test time and measures actual texture/pointer differences and release; this is not 2K/4K production art or a completed hybrid pack. Exact CI pending.

The original motion-texture authoring recipe is `tools/wallpaper/render-tide-motion.py`: local FFmpeg/libvpx-vp9, independent periodic wave fields, no external art, silent output, explicit 640×360 test / 2560×1440 / 3840×2160 profiles, frame-count and stream validation with ffprobe, SHA-256, 100 MiB cap and no overwrite. Local actual test: 640×360, 60 frames at 30 FPS, 2 seconds, 38,231 bytes, VP9, no audio, SHA-256 924e2fb4c9bed914500834a784ff618178976c28cd38f13bd4cea07a2b1a891a. That is a diagnostic texture, not an approved production asset. The 2K/4K profiles are authored but not yet rendered or accepted. Stage a reviewed texture into the fixed source path only after quality/decoder validation; retain original procedural Tide when absent. Failed texture uploads now retire the decoder and do not continuously retry in the animation loop.


### ILW-04C production candidate admission

The existing Tide recipe is now invoked for actual 2K and 4K VP9 candidates in a separate CI workflow. Each candidate is independently probed, hashed and staged only in the CI checkout; the published bytes must match. Both Windows WebView2 runner versions test actual candidate decoding, dimensions, pointer frame differences, neutral procedural fallback and decoder release. The diagnostic fixture remains the default in the existing regression workflow. No candidate is automatically committed, published as a release, or counted among the 24 finished packs. Visual quality, loop review, physical GPU and installer acceptance remain separate gates. The 163 branch names were enumerated; this does not assert a full semantic scan of every branch. Existing Studio Canyon and Studio Fireflies IDs are retained. Cinder Pines identity has not been resolved; Winter Pines is not renamed.


### R5 P95 — recovered publish integrity gate

Recovered the exact R114 implementation and nine tests from cinematic/r87-video-recovery (64a3f7bebab16e2672ad9257281e24507d5177ea), rather than replacing the current wallpaper owner. The existing weather-spatial workflow now runs those unit tests and verifies the tracked built-in source payload against the clean published directory on both Windows runners, including binary SHA-256 equality, bounded UTF-8 CRLF equivalence to the Git blob, unexpected/missing files and LFS pointer rejection. The inventory is captured before the WebView test creates temporary diagnostic media. This gate intentionally does not run against ILW-04C's separately staged untracked production candidate; that workflow has its own exact candidate hash gate. No old trial host, historical workflow or obsolete renderer reactivated. This is publish integrity, not a visual/rights/installer approval. Exact-head results pending.


### R5 P96 — exact capability marker fix (delta only)

Windows inventory run 50807049175 built and published on both runners with 0 compiler errors but rejected 1/267 tracked wallpaper files. Artifact 17439368995 independently read: `compact-addon-v1.capability`, source differs from tracked blob; 266 verified (236 standard, 30 preview), 24 text CRLF equivalents. The marker is plain text at source blob 6c714967766e5a1ab8a41e7148707ac5c231fd64. Admit strict CRLF canonical equivalence for that exact path only; still require raw publish/source SHA256 equality. Add four tests for the exact marker, changed content, mismatched publish bytes and unrelated capability extension. Report individual errors in CI logs. No repeated ancestry scan or restored assets; prior accepted work remains unchanged. Exact new CI pending.


### R5 P97 — three additional layered/local pointer responses (OPS-03, delta only)

At f41c702 the Canyon/Snowfall/Fireflies shaders already opted out of the global warp; Aurora, Dunes and Tide still used it. Retain the current original scenes, catalog IDs, posters, all other scene shaders and existing shared pointer state. Aurora shifts the three existing ridge layers by distinct depth factors and adds a bounded ripple only within the lake. Dunes shifts its four existing sand ridges by depth and applies a bounded local sand streak; no movement of the sun. Tide keeps its existing optional WebM texture and localized water wake, now without full-frame warp or wake originating above the horizon. Neutral strength remains the original procedural composition. No new texture, second renderer, external dependency, or physical GPU claim. Source tests and actual WebView fixed-time tests now require changed foreground pixels, unchanged top sky and exact zero-strength equivalence for all three. New CI pending; no claim of finished wallpaper pack or visual acceptance.


### R5 P98 — Red Canyon and Firefly Hollow visual source refinement

Existing Studio Canyon and Studio Fireflies (two of 30 original native scenes) receive original shader artwork improvements without new IDs or a second renderer. Canyon uses distinct distant mesas, irregular cross-beds, fractures, ledge shading, gravel, shoreline foam and bank reflections with local water response. Fireflies uses mixed woodland silhouettes, soft moonlit haze, moss, moving foreground grasses, varied green-gold lantern pulses and quiet intervals. The existing 30-second periodic phase and scene-specific pointer routing remain, alongside all original fallback posters, pause/release and gallery identity. Natural design research: NPS Zion geology and Smokies firefly flash patterns; no imported media. Scope is an existing-art delta, not the 24 new packs or resolution of Cinder Pines. The existing weather validation workflow stages only the exact predecessor and published current shader files in temporary runner storage, captures real 2K and 4K neutral frames through the same Studio draw path, reports PNG dimensions, hashes and hosted rendering time. No art approval, physical GPU, installed playback or final pack completion inferred until reviewed. Exact CI pending.


### R5 P98B — evidence harness compile correction

P98 source `235514365162a2189501d3c5dd8b8b1d76068345`: both Windows weather builds, publishes and 267/267 exact wallpaper inventory passed. The new comparison harness failed compilation (CS1525, CS1073, CS1012 at the raw JavaScript literal); ILW render jobs 2/2 succeeded but decode jobs 0/4 due to that same shared harness compile error. No remaster images were captured. The design and continuity gates passed. Fix only test plumbing: ordinary raw JavaScript function with separately serialized options, bounded complete PNG chunk transport, required frame counts, exact predecessor archive blob verification, early harness compilation and no duplicate harness build. All shipping shader source and fallback assets unchanged. New exact CI pending. No visual or physical acceptance inferred.


### R5 P99 — Winter Pines and Aegean Caldera, plus raw evidence input correction

P98B exact commit 3a732314f08f98cd286afce2cbaead0e3c916dd4: ILW-04C run 50845750733 completed success (2 render and 4 decode jobs), design/continuity passed. Weather 50845750797 stopped on both runners at predecessor studio-landscapes.js blob mismatch after the test harness compiled. No comparison images captured. Replace archive extraction with binary git cat-file blob via Python, retain strict raw blob hash, do not relax integrity. Scope now four existing authored scenes in the cumulative capture, 8 frames at 2K on each runner plus 8 at 4K on 2025. Winter Pines adds shaded mountain gullies, snow-loaded foliage, bark/needle detail, drift shading and localized flake motion. Aegean Caldera adds distant island, three strata planes, lava/tuff materials, stepped rim village silhouettes, water-only local pointer response, reflected light and boat wake. Original catalog and posters unchanged; Cinder Pines identity unresolved, no substitution. Seven scene-specific pointer routes, four scoped artwork source refinements across P98/P99; no pack or final visual acceptance. Exact CI pending; no repeated archaeology.

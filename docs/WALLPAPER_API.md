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

- Four historical core source documents and 15 targeted branch tree inspections (some initial encoded-ref queries failed and were retried by SHA); older 2.6.0-beta and review/wallpapers-100-addon-r19-handoff preserve the original engine docs. Main and later integration lines retain ROADMAP-100-EL or successor coverage records. Prior 161/161 active branch history reconciliation does not establish semantic parity. Library search returned weather patch/preview material but no additional matching original engine plan. Not an exhaustive read of every historical file or commit.
- Current owners verified: WallpaperWindow/WallpaperBridge (one pointer and data pump per visible screen), WallpaperManifest, WallpaperPackages, WallpaperGalleryCatalog, AppActivity, AppSettings, WebView2Support, OtherAudioDetector, DiscordPresence, MediaSource, existing WebM conversion in R41 merge 03C, existing Studio scenes and Signature sample. Pause/fullscreen/lock/RDP/battery/screensaver/high-load code exists; no physical certification inferred.
- Historical ProcessFreezer and ApplicationWallpaper source filenames are absent in current tree; existing WallpaperHeavyPause setting remains. Do not silently restore process suspension or arbitrary executable embedding. Audit intentional removal, owner/lifecycle/security implications and any equivalent current code before implementation. Separate process renderer and optional libmpv require original owner approval; not silently enabled. Historical per-monitor independent freeze and focus-pause TODOs remain separate, not done by this pass.
- Existing ILW-02/03 source 141d4d3 passed Windows 2022 and 2025 published WebView2 fixed-time comparisons (run 50767993404), 26 build warnings, zero errors on each. Synthetic input with software WebGL is not native mouse/GPU acceptance.
- This pass fixes local subscription lifecycle and archives the usable current API contract, not all historical requirements or new media. Exact new tests and actual native interactive acceptance pending. Use the existing ILW registry, not a parallel roadmap.

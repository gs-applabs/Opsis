# U68 — Audio ownership boundary for Media Suite 3.0.0 (design gate, not certified implementation)

Verified at OPSIS U67 `d6a220236d8e10d2b9592654199493a1d4d6daca` and Media Suite feature branch `feat/r16-31-tiff-gallery-batch` at `dd4b46c43acbaed0e6f4c01c137bbd4a3277f7f1`. Canonical Media Suite scope: `docs/MEDIA-SUITE-3.0-MASTER-ROADMAP-EL.md` (R14/P1 unified player, P3 single-owner native/web/external DSP, P7 ecosystem). The Media Suite `master` is older 2.4.2-era documentation and MUST NOT be used as evidence of absent 3.0.0 functionality.

## Ownership — mandatory before further audio implementation

| Capability | Owner | OPSIS action |
| --- | --- | --- |
| Music/video playback, playlists, transport, metadata, codecs, conversion | Media Suite 3.0 | Reuse installed app/plugin and documented contract; do not implement a parallel player. |
| Audio effects, EQ, compressor, normalization, limiter, loudness/headroom, DSP routing | Media Suite 3.0 | Do not clone DSP/UI/preset library. Existing OPSIS EQ/Equalizer APO is **legacy conditional Windows-wide configuration**, not a substitute for Media Suite DSP. |
| Live now-playing/flyout/SMTC | Media Suite 3.0 / Windows OS session | Reuse Windows media session or a **documented, versioned** Media Suite feed when available; the current Media Suite plugin is launcher-only and advertises no live feed. Never invent one or create a competing poller. |
| Windows desktop personalization/event sounds and host-independent Windows volume/endpoint UI | OPSIS | Retain only genuinely OS-host features not planned for Media Suite, while preserving existing behavior. |
| Audio-reactive desktop wallpaper/widget | OPSIS presentation host | Reuse bounded existing AudioSpectrumService; do not create an alternate audio capture engine if shared provider becomes available. Suspend when invisible; no media playback. |

## Safety / integration gates

1. **No automatic simultaneous DSP**: Media Suite player DSP and Windows-wide Equalizer APO can stack. Do not silently write system-wide APO config on Media Suite preset import or player activation. The existing U67 import warning/consent is a minimum safeguard, not proof of exclusive routing. Before production, add an opt-in route decision with verifiable bypass/current ownership; never claim it works without physical output tests.
2. Keep the existing U67 strict ten-band EQ+optional bass subset import, reject malformed/ambiguous/nonfinite fields, clearly label extra effects and multiple presets as **not transferred**. Import does not migrate live DSP state.
3. Do not remove the existing Equalizer APO settings without migration and regression evidence. Do not promote it as a new independent player/audio enhancement engine.
4. Plugin/card is an installed-only launcher. Live media control awaits a stable Media Suite-owned contract, exact versions, explicit command/ACK semantics, teardown, security/accessibility and real Windows validation.
5. The Media Suite 3.0 native-DSP branch still has an unresolved **physical audio endpoint** acceptance gate. Never certify audio routing from code/CI-only tests; keep actual playback, no double processing, device switch, stop/dispose and rollback scenarios blocked until hardware verification.
6. No forced installation, background audio service, standalone duplicate FFmpeg, timer, FFT worker, or regression against OpsisUI/legacy applications. No changes to Media Suite repo in this OPSIS-only pass.
7. Update the **existing** G12/G22/G23 records in `docs/SOURCE-CONSOLIDATION.json` in the next substantive code pass; this document is a cross-repo ownership contract, **not** an alternative roadmap. No percentage increase or G12 closure is justified by documentation alone.

## Evidence / follow-up
- OPSIS U67 PR #52: https://github.com/gs-applabs/Opsis/pull/52
- Media Suite 3.0 roadmap: https://github.com/gs-applabs/OpsisMediaSuite/blob/feat/r16-31-tiff-gallery-batch/docs/MEDIA-SUITE-3.0-MASTER-ROADMAP-EL.md
- Media Suite plugin: `opsis-plugin/src/MediaSuite.OpsisPlugin/MediaSuitePlugin.cs` (launcher only)
- Existing OPSIS code owners: `src/Services/AudioEqProfile.cs`, `EqualizerApoService.cs`, `MediaSuiteDetector.cs`, `src/UI/MainWindow.cs`
- Remaining: versioned capability handshake; explicit mutually-exclusive player DSP / APO route decision; exact-head Windows build/integration plus physical audio gate. These are **not implemented** by this note.

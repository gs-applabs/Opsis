# OPSIS intro (Spectrum V2 Footer R5, per application)

`r5/intro.webm` is the approved Opsis edition (1920x1080, 20 fps, 15.03 s, VP9 + Opus), supplied by the user as part of
`Spectrum-V2-Footer-R5-all-apps.zip`. SHA-256: `085ea37f65ddbd865fbb33a88ce810eb0047d417a62397e719625ae4789317e3`.
It replaces the earlier generic intro; R5 corrects the spelling of «Χρονικολόγιο» (video re-encoded from R4, same audio). The build copies it unchanged and fails when its bytes differ (IntroR5.targets).
Since 2026-12-10 the application ships `r5/intro.mp4`, an H.264 High + AAC transcode of that WebM (owner decision: intros are MP4 only);
SHA-256 `35a74f4e3752d8f899742c9ca7f6e726770a3d09953492f10ac9eb125f69e539`. The WebM stays here as the approved source.
The captions are baked into the video in Greek; the player draws nothing over it (skip, mute, reduced motion and the watchdog are unchanged).
`render.py` and `soundtrack.py` are the authoring history of the earlier version.
`assets/intro/poster-clean.png` is a frame of this video (reduced motion / loading still).

2026-12-10: `intro.mp4` is now transcoded from the owner-supplied ending edit of that WebM (`OPSIS-R5-Spectrum-ending-review.zip`,
SHA-256 `1f13a781a6e97b76edf58548a2e52e0dc39578031b9adabdb5ac31ff1b90d8ba`, script `tools/intro/edit-r5-spectrum-ending.py` on
`qa/intro-r5-spectrum-ending-only`): the Spectrum icon stays to the end. The video is shown again, replacing the still-icon player.

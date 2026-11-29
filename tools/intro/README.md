# OPSIS intro (Spectrum V2 Footer R5, per application)

`master/intro.webm` is the approved Opsis edition (1920x1080, 20 fps, 15.03 s, VP9 + Opus), supplied by the user as part of
`Spectrum-V2-Footer-R5-all-apps.zip`. SHA-256: `085ea37f65ddbd865fbb33a88ce810eb0047d417a62397e719625ae4789317e3`.
It replaces the earlier generic intro; R5 corrects the spelling of «Χρονικολόγιο» (video re-encoded from R4, same audio). The build copies it unchanged and fails when its bytes differ (IntroAssets.targets).
The captions are baked into the video in Greek; the player draws nothing over it (skip, mute, reduced motion and the watchdog are unchanged).
`render.py` and `soundtrack.py` are the authoring history of the earlier version.
`assets/intro/poster-clean.png` is a frame of this video (reduced motion / loading still).

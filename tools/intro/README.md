# OPSIS intro (Spectrum V2 Footer R4, per application)

`master/intro.webm` is the approved Opsis edition (1920x1080, 20 fps, 15.03 s, VP9 + Opus), supplied by the user as part of
`Spectrum-V2-Footer-R4-all-apps.zip`. SHA-256: `6936ebd578698e5ba0e0801e6c4e0b81510838c5db22ad0984e76617aaca96ae`.
It replaces the earlier generic intro. The build copies it unchanged and fails when its bytes differ (IntroAssets.targets).
The captions are baked into the video in Greek; the player draws nothing over it (skip, mute, reduced motion and the watchdog are unchanged).
`render.py` and `soundtrack.py` are the authoring history of the earlier version.
`assets/intro/poster-clean.png` is a frame of this video (reduced motion / loading still).

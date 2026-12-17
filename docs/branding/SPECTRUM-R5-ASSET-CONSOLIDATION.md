# Spectrum Universe — R5 asset retention and cleanup (2026-11-29)

Status: **R5 is the active intro candidate, not an installer release.** R4 is superseded and must not be deployed. This branch is separate from the frozen RC2-R2 certification.

## Local source of truth awaiting binary import
- Spectrum-V2-Footer-R5-all-apps.zip (43,392,092 bytes), SHA256 `df01641cde1c29052fbcb4dd91c568725794b602119c4ef69e49c62b32693502`.
- OPSIS-INTRO-CUMULATIVE-BACKUP.zip (85,034,086 bytes), SHA256 `4f2d09af3736a19e71421c34880c9948c55346a7d0b837eceaca202a5a733bde`.
- Backup includes both original R4 and current R5 ZIPs, exact fix_titles.py and pack_r5.py, reference PNGs (hero.png, orbit.png, opsis-title.png), sample frames, QA and checksummed MANIFEST.json.
- R4 ZIP SHA256 `46e0638834f9b5aa64827750ee71cc91ed0a3b99729fea549811543a93c96add`.
- Original R4 generator and earlier rejected generators are not in the currently mounted workspace; recover them from their original source or prior archives before claiming preservation.
- Binary files are **not uploaded** by this commit. No existing remote binaries are deleted. Direct Git access from the workspace failed DNS; text connector is operational. Do not mark the import as complete.

## Import
Run `python tools/branding/import_spectrum_r5.py /path/to/OPSIS-INTRO-CUMULATIVE-BACKUP.zip` from the repository root. It validates all manifest entries and every R5 video checksum, stages active assets and exact historical methods and their required inputs into a distinct branding directory. Review before committing; no installer path changes are automatic. The importer refuses to overwrite a different existing file. Preserve old generator versions and unique inputs in an archive rather than deleting the only recoverable copy.

## Reproduction
Use Linux /mnt/data. Extract the archived R4 ZIP to /mnt/data/r4work; copy original scripts to /mnt/data; copy reference hero.png, orbit.png and opsis-title.png to /mnt/data. Run fix_titles.py then pack_r5.py with Python, numpy, OpenCV, Pillow, installed Lato fonts and FFmpeg/ffprobe with libvpx-vp9. R5 is a title correction over encoded R4, not a reconstruction of its original animation generator.

## Acceptance
Nine videos; 1920x1080, 20fps, 300 frames, duration 15.028s, original Opus payloads preserved in prior technical validation. Sampled visual review only, no full playback certification. Installer integration and old remote asset deletion are pending a complete path and dependency audit. Do not alter the frozen RC commit.

## Permanent retention rule
One active asset set per family, one cumulative local backup, and versioned creation scripts, parameters, inputs and rejected methods. Retain all unique source material until verified remote import; remove redundant local staging only after checking archive integrity. Avoid duplicate installer assets and preserve Git history; no force pushes or history rewrites for cleanup.

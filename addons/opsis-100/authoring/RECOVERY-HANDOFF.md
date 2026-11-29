# Wallpaper add-on recovery — 2026-11-29

## Immutable inputs
- Host RC2-R2 remains frozen at bfa58869cfd501d1f224fca361361984eee08c9f.
- Published add-on: wallpapers-addon-v1.3.0, 213233755 bytes, SHA-256 f46b09acb8236e1fe2befd83102c1b4ad6e58885c6fdac11c64d15c685a5d624.
- Published host v2.8.0.2511 setup SHA-256 ea3bc042d0edc98c530fc0c3c9312c49fa612face406a5b920829f7be398837b; used only inside disposable recovery VM.
- Published add-on notes claim 112 entries: 100 animated scenes, Glass Signature, 8 European capitals, Ancient Rome, and two MP4 videos (Water Ripples, Christmas Spectrum). They explicitly do NOT certify video playback or clean Program Files install.

## Verified evidence
- Run 46295228194: downloaded installer and passed published SHA-256; Linux innoextract 1.9 failed with "Unexpected setup loader revision: 2" and "Could not determine setup data version".
- Commit 1b2c424289f0596c286d159aa8df25600359356b replaces extractor with native Windows 2025 installation of both hash-pinned published binaries. Run 46295586252 was queued when inspected. No successful recovery or new EXE is claimed.
- Workflow records host baseline, changed/new files, removed host paths, per-file hashes, video paths, index counts and logs. It uploads evidence even on failure. Recovered files exclude Inno uninstall machinery; the original setup source/identity is not inferred from payload.

## Ordered release gates
1. Inspect exact recovery run, artifact inventory, actual manifest names (opsis-wallpaper.json), IDs, paths, posters, checksum files, install log and old addon registry/uninstall identity. Distinguish built-in samples from installed add-on. Confirm original 112 entries by ID, not merely index count.
2. Recover original approved Spectrum R6 Part A/B and generator source, new Opsis wallpaper/static variants and remaining approved media. Library metadata exists but raw materialization was denied; no replacement lookalikes or placeholder artwork. Never include rejected Christmas Spectrum V4.
3. Reconcile recovered media against existing host discovery at wallpapers/packs/opsis-100 and native Weather expansion. No second Ancient Athens, no duplicate IDs, no duplicate engine. Ancient Rome and Europe retain review gates; do not claim geographic/renderer approval from an inventory.
4. Preserve original Inno installer identity only after evidence verifies it. The published 1.3.0 notes require uninstalling 1.2.0 first; do not assume safe upgrade. Validate explicit migration, preservation of host files and unrelated plugins, clean install, reinstall, upgrade and uninstall in disposable Windows VMs.
5. Produce installer and checksum only after actual payload is present and validated. Preserve original published release; no overwrite, no modification of RC2-R2 or main without separate approval. Certify WebView2 playback and visual fidelity separately.

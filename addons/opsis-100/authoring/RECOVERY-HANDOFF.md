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

## GIGA PASS — host compatibility and RC2 corrections
- Native recovery run 46295586252: both published installer hash checks passed; installation steps returned success; inventory completeness gate failed. Evidence artifact 15324550736 retained. No verified full payload yet.
- Compatibility audit run 46296260760 compares default Program Files install before/after, registry, executables, renderer changes, and manifests. Last observed status: queued; conclusion: none. Do not assume pack-only changes until evidence is checked.
- RC2-R2 ten workflows completed: seven successes, three failures (desktop audit 46161637265; exhaustive VM 46161637243; ecosystem ABI 46161637371). Frozen SHA unchanged.
- Isolated branch fix/3.0.0.3200-post-rc2-audit restores Start Studio presentation synchronously before scan (71e6ef958f9ca6c671259586413593a5adde4700), installs only pinned Electron lifecycle binary in CI (51b64385b47ac380760f0b2e7e4bd650c39aeb93), enables full UI matrix and logs exact independent UI problems; latest correction SHA 072b1e1bf862b0355b87df57c240faafbea46666. These corrections are unverified until new Windows runs pass. Independent UI audit root cause is still open; previous resource trend alone is not proof of leak or its absence.
- Architectural rule: optional add-on carries data only; native reusable features belong in the host, do not allow addon to overwrite host files or duplicate renderers. No direct host feature migration yet because payload diff is not available.

## GIGA PASS — recovery breakthrough
- Compatibility run 46296260760 completed successfully as an audit, NOT as an addon installation certification. Prior temp-path run delta=4, indexes=0, videos=0. Default Program Files run also installed only helper files, including Pack-Common.ps1 and Uninstall-Wallpapers.ps1; zero videos and zero removed host files. Full old install log shows temporary extraction of opsis110/wallpapers/packs/opsis-100/abstract-01-helix-loom and other original scenes. This proves embedded content exists; post-extraction transfer failed or did not complete. Exact script failure remains to diagnose.
- 0dd2a8361c40b547c0d985f60a1fc62d436b55fa: native Windows capture of same-volume temporary files by hardlinks while Inno extracts, with 90-day preservation of partial or full bytes; run 46297377799.
- c53f70c10a93d91d0938bbd7bf870c011abb589c: direct independent extraction using hash-pinned crazy-max/innoextract v1.13.0; preserves temporary payload and verifies embedded checksums. No installer is executed by this method. Inno 7.1.1 support must be verified by actual result, not assumed from 7.1.0 support.
- Canonical missing R6 files: OPSIS-Spectrum-R6-Part-A.zip, OPSIS-Spectrum-R6-Part-B.zip, OPSIS-Spectrum-R6-Seasonal-Source.zip. Prior history links exist but exact Library title search yielded no results; no confirmed GitHub bytes. Continue recovery; do not generate substitutes. Preserve all originals and generator source separately when located.
- Once bytes are recovered, archive them before making any changes; stage only data/scene scripts in the existing pack discovery root, preserve original manifests and hashes; do not use old helper installers as runtime components. Validate actual counts by ID and test direct installation into the RC host. No new installer claim until compiled and tested.

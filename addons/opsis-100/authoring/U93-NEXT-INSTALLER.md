# U93 — next unified installer (1.4.6 REVIEW)

Host source: a61d36d32a230c4796d43b82b170c61c5096b7e4 (U90), inherited through U91/U92. Baseline 1.4.5 Windows CI run 46352885800 succeeded on older RC host; it is not evidence for U90.

The recovered migration code is a draft adaptation of f293c3bc00ba444d6e571e81a2c332a8e968459e. New identity and folder follow the previous migration pattern; 1.4.5 registration and folder are preserved in backup and retired only after installation success. The prior uninstaller is never invoked. The source is intentionally compile-blocked: unknown original asset hashes and complete staging are still missing. Do not remove the guard merely to produce an EXE.

Run the read-only local audit with Python 3.12+ from any working directory:

```powershell
python addons/opsis-100/authoring/audit-next-installer-inputs.py "$env:USERPROFILE\Downloads" "$env:USERPROFILE\Documents"
```

The audit hashes ZIP/WebM files, reports exact known matches and named candidates, and does not extract or execute them. A named candidate without a recorded matching digest is not approved. Output may contain local paths; redact before sharing publicly. The audit never enables a build.

Cyberpunk V5 and all held proposals are excluded from 1.4.6; future integration follows new technology certification. Preserve all prior approved content, including separate static Christmas. Full staging, rollback and physical playback remain open. No main merge or release.

## U105 — actual baseline recovery (2026-12-04)

- [Payload archive, artifact 15345292444](https://github.com/gs-applabs/Opsis/actions/artifacts/15345292444): downloaded, SHA-256 verified against the recorded baseline; 1295 members.
- [Tested 1.4.5 REVIEW artifact](https://github.com/gs-applabs/Opsis/actions/runs/46352885800/artifacts/15346489469): ZIP and EXE independently rehashed and matched. Historical test report says playback not verified and approval not granted.
- Exact recovered member hashes and decoded dimensions/duration are recorded in NEXT-INSTALLER-INVENTORY.json. Ancient Rome scene is 1672x941, European Rome preview 1920x1080, two older VP9 videos 1920x1080 at 60 fps for 60 s. Christmas is not V6 and Water Ripples is not proof of R6. No original UHD Athens/Rome or newer approved versions recovered. Do not waive strict UHD or 1.4.6 build guards.

For local recovery, download and retain the original ZIPs; run the existing audit with --scan-all-zips on a dedicated folder of candidate files. A matching baseline archive hash certifies the archive identity, not individual missing approved versions.

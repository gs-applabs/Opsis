# U93 — next unified installer (1.4.6 REVIEW)

Host source: a61d36d32a230c4796d43b82b170c61c5096b7e4 (U90), inherited through U91/U92. Baseline 1.4.5 Windows CI run 46352885800 succeeded on older RC host; it is not evidence for U90.

The recovered migration code is a draft adaptation of f293c3bc00ba444d6e571e81a2c332a8e968459e. New identity and folder follow the previous migration pattern; 1.4.5 registration and folder are preserved in backup and retired only after installation success. The prior uninstaller is never invoked. The source is intentionally compile-blocked: unknown original asset hashes and complete staging are still missing. Do not remove the guard merely to produce an EXE.

Run the read-only local audit with Python 3.12+ from any working directory:

```powershell
python addons/opsis-100/authoring/audit-next-installer-inputs.py "$env:USERPROFILE\Downloads" "$env:USERPROFILE\Documents"
```

The audit hashes ZIP/WebM files, reports exact known matches and named candidates, and does not extract or execute them. A named candidate without a recorded matching digest is not approved. Output may contain local paths; redact before sharing publicly. The audit never enables a build.

Cyberpunk V5 and all held proposals are excluded from 1.4.6; future integration follows new technology certification. Preserve all prior approved content, including separate static Christmas. Full staging, rollback and physical playback remain open. No main merge or release.

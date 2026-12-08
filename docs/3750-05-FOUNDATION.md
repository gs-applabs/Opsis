# 3750-05 — Core events, settings, resources and actual lifecycle VM

Base bf40551d; both prior CI 48028037758 and 48028037791 succeeded. R3 GS3-O18/O19/O22 partial.
- Existing SettingsSaved and EffectiveChanged events retain subscribers and synchronous delivery; common dispatcher isolates listener errors. AppSettings.Peek remains the only settings cache, no second settings store or event bus registry.
- ResourceEvidence shares validity and RAM calculation; AppActivity retains high-load hold when an enabled metric is unknown. No extra sampler, GPU polling or new dependency.
- Existing desktop owner rollback covers optional hotkeys, hooks, rules, cursor and desktop icons; wallpaper runtime cleanup registered. VM checks reject failed normal shutdown, not merely a pre-exit report.
- Extract original 3600 published executable acceptance into one shared Windows PowerShell-compatible script; 20 native-only restarts and 5 widget/full/reduced/native transitions. 3750 core CI runs both on both runners. No forced process kill except fixture timeout. No release certification.
- Complete dependency-ordered lifecycle, cancellation deadlines, per-module budgets, physical AMD and 0.7.0 remain open. Local Claude Code changes unavailable.

- Preserve the original feature override fail-soft read behavior and reject undefined tiers. Real isolated AppSettings save/listener/cache regressions added to ExperienceSmoke, independent of the pure dispatcher checks.

- Initial d745e66e CI 48030648815: both runners compiled and passed 52 pure checks, 20 native-only clean exits each; first widget restoration failed with empty names on both. PS5.1 UTF-8 Set-Content emits BOM, while ParsePortable accepts raw BOM-free JSON. Write fixtures with explicit UTF8Encoding(false); preserve strict widget assertions and parser. Include actual widget report and runtime logs. Revalidate exact new HEAD before closing any VM gate.

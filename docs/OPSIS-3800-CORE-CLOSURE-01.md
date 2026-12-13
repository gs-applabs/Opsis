# OPSIS 3800 — CORE CLOSURE 01/06

Base fdfdc4513bfe41ffc8c553a10a0aeabe46965786. Existing branch only. Start uses the existing ReplacementTaskbar, DesktopLauncher, HotkeyManager and ShellAuthorityManager; no parallel owner or Windows shell binary changes.

Implemented: explicit display identity and same-display toggle; cross-display transfer; per-display close on suppression/removal; anchor reconciliation on existing owner tick and DPI changes; current Explorer identity and compatibility/fullscreen checks at invocation; no-repeat Start registration; explicit invocation after Studio modal closes; owned shortcut-conflict dialog survives deactivation; stale window PID/thread check; failed shortcut/restore actions reported; popup cancellation also on disposal. Enabling overlay refuses known conflicting owners before persisting preference. Regression assertions cover owner identity, admission, monitor identity and negative-coordinate bounds.

Not complete: native Win-key interception/exclusive Windows Start takeover not implemented; existing native fallback retained; no private shell ABI or patching. Real multi-display/DPI, actual Explorer restart, visual/accessibility and physical desktop acceptance outstanding. No claim of full package certification. No changes to OPSIS 3.0 or active CI cancellation.

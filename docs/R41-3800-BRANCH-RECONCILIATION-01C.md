# 3800 active branch reconciliation — 2026-12-17

Merge parents: 9433508c981209199fa3024c066df03f531898af, 24cb61922e53ad1e357c84de61f94909f81cb7bb. Merge base: b183c1782784a8d1f71614f1470e570a8652c974.

Three complete recursive trees: 45 identical changed paths, one parallel-only historical parity document, 13 overlapping paths. Compared current and parallel source for all 13; retain current implementation, including:

- AppSettings, WallpaperWindow: parallel source lines already present; WebView2 retirement and no process-tree freezing retained.
- ShellEngine, ShellStartEngine, StartMenuKey, TaskbarMouse: newer centralized ShellAuthorityManager admission replaces older direct guard/cached advisory; retains Windows update and area-specific mod gates, keyboard compatibility, runtime journal.
- StartStudioPreferences, DesktopLauncher, ClassicStartMenu, ReplacementTaskbar, MainWindow.Era and MainWindow: retain independent companion style, DPI/placement improvements, EPIFANEIA controls, historical art default and Explorer actions.
- DeskFlipEngine: retain explicit style override and disabled global keyboard registration.
- Preserve historical docs/PARITY-3.3.0.3700.md as provenance only. Its earlier DONE claims, Windows-key capture and 3.3-to-3.6 delivery sequence do not establish current 3800 acceptance or override current owner policy.

Additional source correction: after the second native taskbar load failure, Downgrade clears TaskbarEngineButton as well as other native part settings; prevents saved button override leaving Active(Current) true. No runtime tests or visual acceptance. Exact original historical appearance, full Windhawk provider parity, EPIFANEIA genuine refraction and other unresolved implementation remain. No release. Other branches require separate disposition.

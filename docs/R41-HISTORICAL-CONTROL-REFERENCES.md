# R4.1 historical control reference gate

Each era is referenced against its own shipping desktop interface; Windows 11 Fluent is not a base for earlier eras. Genuine inherited designs may coincide (e.g. Vista/7 Aero command buttons). A different hash alone is not fidelity. Record the version, control, screenshot or guide, dimensions, normal/hover/pressed/disabled/default states and any uncertain measurements before promotion. Original artwork only; do not redistribute Windows binaries or font files.

## Reference ledger

| Era | Reference | Design observations | Status |
|---|---|---|---|
| XP Luna Blue | [Microsoft Windows XP Visual Guidelines (2001), controls](https://aresluna.org/ui-style-guides/Windows/Windows%20XP%20Visual%20Guidelines%20%282001%29/controls.htm) | Neutral cream toolbar, 16/24px toolbar icons, minimally rounded 75x23 command buttons, navy border, orange hot ring, blue default ring, green checked mark, segmented green progress. The toolbar is not a row of dialog buttons. | Button and checkbox paint authored; exact screenshot acceptance pending |
| Vista Aero | [2006 contemporary Vista UI tour](https://www.computerworld.com/article/1642857/visual-tour-vista-s-new-ui.html), [Aero source comparison](https://libwinui.com/background/themes/aero/) | Glossy neutral button with split face, blue hot/default feedback; light checkbox with colored check, not a filled modern toggle. Glass frame distinct from ordinary controls. | Shared Aero control geometry authored, Vista-specific pixel measurements still provisional |
| Windows 7 Aero | [Microsoft Windows 7 command buttons](https://learn.microsoft.com/en-us/windows/win32/uxguide/ctrl-command-buttons), [controls](https://learn.microsoft.com/en-us/windows/win32/uxguide/controls), [Aero source comparison](https://libwinui.com/background/themes/aero/) | Segoe UI 9pt, split-gloss gray button and blue hover; check well, visible focus, shared Aero legacy. | Button/checkbox paint authored; physical screenshot pending |
| Windows 8 | [2012-era desktop review](https://www.techradar.com/reviews/pc-mac/software/operating-systems/windows-8-1093002/review/3) | Square desktop frames/ribbon tabs; distinguish desktop common controls from full-screen Start. Retail 8 vs 8.1 Start button must be separately recorded. | Reference only; current custom control implementation not certified |
| Windows 10 | [Windows 10 introductory desktop reference](https://zisman.ca/win10/), [2016 desktop button discussion](https://www.tenforums.com/general-support/54804-unable-see-selected-buttons.html) | Flat desktop/Win32 controls are not necessarily identical to UWP controls; rectangular frames; task indicators. | Reference only; independent Win32 reference matrix pending |
| Windows 11 | [Microsoft geometry](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/geometry) | Modern controls 4px radius, top-level surfaces 8px; legacy Win32 remains a distinct reference target. | Reference only; no backport to previous eras |

## Current scope
- Custom authored paint is enabled for XP/Vista/7 companion command buttons and checkbox only. Existing native WinForms interactions, focus, keyboard and accessibility remain; high contrast and Spectrum retain host appearance. Exact colors/radii of XP are approximations based on illustrated states, not measured Microsoft bitmap copies. Aero shares a documented gradient grammar; no artificial divergence is required.
- Existing Explorer native controls (combo/dropdown, scrollbars, trackbars, progress and tabs) are **not** yet reconstructed. Do not mark them complete.
- Full desktop/tray state, Explorer layout, DPI variants and historical screenshot comparison remain required. Compare source screenshots against live OPSIS, not mockups. Do not promote solely on smoke-test hashes.

## Tray and progress research (PASS 20)
- [Microsoft XP visual guidelines, controls](https://aresluna.org/ui-style-guides/Windows/Windows%20XP%20Visual%20Guidelines%20%282001%29/controls.htm): segmented green progress, distinct thumb/track/arrows, pointed horizontal slider, separate notification area tone. These are future implementation targets, not closed items.
- [Windows 7 notification area](https://learn.microsoft.com/windows/win32/uxguide/winenv-notification): power and network when applicable. [Windows 11 battery redesign announcement (2025)](https://blogs.windows.com/windows-insider/2025/02/28/announcing-windows-11-insider-preview-build-27802-canary-channel/): later builds distinguish charging colors; do not assume every Windows 11 release has the same icon.
- [PowerStatus](https://learn.microsoft.com/dotnet/api/system.windows.forms.powerstatus), [NetworkInterface](https://learn.microsoft.com/en-us/dotnet/api/system.net.networkinformation.networkinterface.getisnetworkavailable): actual battery state, network interface availability (not Internet access). Authored battery glyphs are approximate until per-era screenshots are compared.

## PASS 21: determinate progress and volume flyout
- [XP control reference](https://aresluna.org/ui-style-guides/Windows/Windows%20XP%20Visual%20Guidelines%20%282001%29/controls.htm) and [Windows 7 progress guide](https://learn.microsoft.com/en-us/windows/win32/uxguide/progress-bars) distinguish determinate from indeterminate; [historical Win32 progress comparison](https://revelation.wiki/doku.php?id=third_party_content%3Arevdevx%3A16595.6021990741) documents Aero smooth/segmented variants. We implement XP segmented and Aero smooth for confirmed clipboard item counts. No fictional byte percentages. Existing host fallback for other eras is not a completed historical reconstruction.
- Volume-only flyout uses existing XP/Aero command and checkbox artwork and fonts. Native slider remains unmodified; no attempt to claim it is an authentic XP slider. Quick Settings remains an original Spectrum surface.

## PASS 22: selection and icon-size evidence
- XP 2001 controls guide specifies the 16px radio glyph, disabled text RGB 161/161/146, white combo field and disabled RGB 201/199/186. The native combo outer frame is still a fallback. Radio buttons are used only for mutually exclusive saved-session opening scopes, following the Windows 7 radio guide.
- Microsoft Vista/7 icon guidelines require front-facing artwork at 16px and smaller, rather than a scaled perspective view. Windows 11 lineage is distinguished from retail Windows 10 using Microsoft's March 24, 2021 preview changelog and its drive/bin before/after reference. Current artwork is approximate; exact silhouettes and DPI screenshots remain open.

## PASS 24 — slider and context menu
XP 2001 controls guide differentiates pointed horizontal and square vertical slider thumbs, and defines blue menu selection RGB 49/106/197, white background and gray separators. Windows 7 slider/menu guides are independent references for the Aero-era interpretation. Native NM_CUSTOMDRAW is used for the horizontal trackbar only; routing and appearance require runtime evidence. Scrollbar and combo frame remain open.

## Combined PASS 28–29 — modern companion control profiles
Windows 8 retail desktop flat controls referenced independently from Windows 10 Win32 and Windows 11 modern design. Separate artist supports button, check, radio, determinate progress and combo button. Windows 11 modern companion rounding is not a legacy Win32 fidelity claim. Native outer combo frame, scrollbar, slider 8–11 and exact screenshot validation remain open. See central register for sources and uncertainty.

## PASS 30B — scrollbar and slider closure candidate
XP archived controls guide defines scroll shaft, arrows and box; Windows 8 period comparison documents flat treatment; Windows 11 geometry/scroll guides concern modern surfaces. Native GetScrollBarInfo geometry is retained for companion list controls; custom painting is best-effort and respects high contrast/unknown geometry fallback. The host still owns all scrolling input. Modern slider profiles and measured fill are added; dropdown text field outline is bounded to native item rect. Runtime interaction and visual certification remain pending.

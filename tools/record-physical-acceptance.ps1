# Record operator observations only. No installation, elevation, OS changes or
# execution of the selected binary. Run only after separately authorized tests.
[CmdletBinding()]
param([ValidateSet('Original','UI','DeskFlip','All')][string]$Scope = 'Original')
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Windows is required.' }
Write-Host ('OPSIS physical acceptance recorder (' + $Scope + ', read-only except report).')
Write-Host 'Do not install or change settings for this recorder. Record SKIP for untested checks.'
Write-Host 'Perform any actual lock-screen/policy or installation test only in a disposable Windows VM or separate approved test system.'
$raw = (Read-Host 'Full local path of the tested Opsis.exe (blank = no tested binary)').Trim().Trim('"')
$identity = $null
if ($raw) {
    if ($raw -notmatch '^[A-Za-z]:\\') { throw 'Only an absolute local drive path is accepted.' }
    $full = [IO.Path]::GetFullPath($raw)
    if ($full.Substring(3).Contains(':')) { throw 'Alternate streams are not accepted.' }
    if ((New-Object IO.DriveInfo($full.Substring(0,3))).DriveType -ne [IO.DriveType]::Fixed) { throw 'Only a fixed local drive is accepted.' }
    $item = Get-Item -LiteralPath $full
    if ($item.PSIsContainer -or $item.Name -ne 'Opsis.exe') { throw 'Select the tested Opsis.exe.' }
    $current = $item
    while ($null -ne $current) {
        if ($current.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked paths are not accepted.' }
        if ($current -is [IO.FileInfo]) { $current = $current.Directory } else { $current = $current.Parent }
    }
    $identity = [ordered]@{ sha256 = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash; fileVersion = $item.VersionInfo.FileVersion }
}
$checks = [ordered]@{
    'G01-icon-refresh' = 'Actual icon pack visually refreshed in Explorer'
    'G01-static-cursor' = 'Actual static cursor visibly changed for selected role'
    'G01-animated-cursor' = 'Actual animated cursor visibly played distinct frames'
    'G01-restore' = 'Original icon and cursor appearance restored'
    'G15-configure' = 'Actual screensaver configure dialog opened and closed'
    'G15-embedded-preview' = 'Actual embedded preview rendered within its parent'
    'G15-fullscreen-exit' = 'Actual fullscreen screensaver rendered and exited normally'
    'G15-lockscreen' = 'Actual Windows lock screen rendered the approved image'
    'G15-uac' = 'Actual expected UAC consent/refusal behaved correctly'
    'G15-restore' = 'Original screensaver and lock-screen settings restored'
}
$uiChecks = [ordered]@{
    'UI94-01' = 'Theme selector repeatedly changes themes without closing Opsis'
    'UI94-02' = 'Single theme dropdown, keyboard selection and readable current theme'
    'UI94-03' = 'Split absent; saved legacy Split maps to Atlas'
    'UI94-04' = 'Music Visualizer page and controls correctly arranged and labelled'
    'UI94-05' = 'Header logo correctly aligned, transparent and readable'
    'UI94-06' = 'Theme preview actions share a responsive row'
    'UI94-07' = 'Dashboard actions are usable and available'
    'UI94-08' = 'Athens and Rome original image quality and scene appearance verified'
    'UI94-09' = 'Historical Athens scene is separate from configured weather location'
    'UI94-10' = 'Button captions and borders remain aligned and unclipped'
    'UI94-11' = 'Container creation, closing and action order work as requested'
    'UI94-12' = 'Layout, snapshots and organization actions aligned and usable'
    'UI94-13' = 'Keep-visible icons option and preview order correct'
    'UI94-14' = 'Secondary windows follow the OpsisUI layout and design'
    'UI94-15' = 'Personalization tiles have meaningful consistent icons'
    'UI94-16' = 'No internal P1-P5 phase labels visible'
    'UI94-17' = 'Help, History, Find and release/license details function as requested'
    'UI94-18' = 'Family cards show correct app icons and availability'
}
$flipChecks = [ordered]@{
    'G06-01' = 'Ctrl+Alt+F opens DeskFlip, native Alt+Tab unchanged before explicit opt-in'
    'G06-02' = 'Flip 3D, Thumbnail grid and Compact list render and select correctly'
    'G06-03' = 'Arrows, Tab, Shift+Tab, Home, End, Enter, Escape, mouse and wheel behave correctly'
    'G06-04' = 'Alt+Tab and Alt+Shift+Tab registration succeeds and Alt release selects, OR refusal leaves Windows Alt+Tab intact (record notes separately)'
    'G06-05' = 'Restore Windows Alt+Tab button and app exit release all registered shortcuts'
    'G06-06' = 'Focus loss and closing target cancel or refuse stale activation'
    'G06-07' = 'Protected window has no retained thumbnail; presentation and policy hold close overlay'
    'G06-08' = 'High contrast and reduced motion remain usable; multi-monitor and repeated opening do not leak visible windows'
    'G06-09' = 'Native Alt+Tab and Alt+Shift+Tab actually register and release selects (mark NOT_TESTED or FAIL if unavailable; fallback is G06-04)'
    'G06-10' = 'Ctrl+Alt+Shift+J opens/cycles DeskFlip in reverse; Ctrl+Alt+Shift+F still focuses Native Containers; Enter selects, Esc cancels'
    'G06-11' = 'Win+Tab and Win+Shift+Tab actually register and navigate; Enter selects; Esc cancels (FAIL or NOT_TESTED if refused)'
    'G06-12' = 'Alt and Win pair styles independent; restoring one does not remove the other; restore all and app exit restore Windows'
    'G06-13' = 'Open Windows Task View restores Win pair first and virtual desktops remain available; safe refusal leaves Windows unchanged'
    'G06-14' = 'Explicit Win+Shift+Tab only mode opens DeskFlip reverse while Win+Tab opens native Task View; restore all releases the reverse shortcut'
    'G06-15' = 'Experimental Alt remap: Alt+Tab and Alt+Shift+Tab navigate and Alt release selects; Esc cancels; other chords and ordinary typing unchanged; restore returns Windows'
    'G06-16' = 'Experimental Win remap: Win+Tab and Win+Shift+Tab navigate, Enter selects, Esc cancels; no unwanted Start activation; other Win chords unchanged; restore returns Task View'
    'G06-17' = 'Experimental modes restore on app exit, session policy hold and focus refusal; independent restoration works; no input logging or permanent settings'
}
if ($Scope -eq 'UI') { $checks = $uiChecks }
elseif ($Scope -eq 'DeskFlip') { $checks = $flipChecks }
elseif ($Scope -eq 'All') { foreach ($group in @($uiChecks,$flipChecks)) { foreach ($key in $group.Keys) { $checks.Add($key,$group[$key]) } } }
$observations = [ordered]@{}
foreach ($key in $checks.Keys) {
    do {
        $answer = (Read-Host ($checks[$key] + ' [P=observed pass, F=observed fail, S=skip]')).Trim().ToUpperInvariant()
        if (-not $answer) { $answer = 'S' }
    } while ($answer -notin @('P','F','S'))
    if ($answer -eq 'P' -and ($null -eq $identity -or $identity.fileVersion -ne '3.0.0.3600')) { Write-Host 'No matching 3.0.0.3600 binary identity; recorded SKIP.'; $answer = 'S' }
    $note = ''
    if ($key -like 'G06-*' -and $answer -ne 'S') { $note = (Read-Host 'Brief observation (no private details; specify registration success or fallback for G06-04)').Trim() }
    $observations[$key] = @{ result = @{ P='PASS'; F='FAIL'; S='NOT_TESTED' }[$answer]; evidence = 'operator observation'; note = $note }
}
$report = [ordered]@{
    schema = 1; kind = 'manual-physical-acceptance'; createdUtc = [DateTime]::UtcNow.ToString('o')
    osVersion = [Environment]::OSVersion.Version.ToString(); binary = $identity
    scope = $Scope; observations = $observations; automaticCertification = $false
    note = 'Manual observations only; no OS configuration or binary was changed by this recorder. No final release certification.'
}
$out = Join-Path ([IO.Path]::GetTempPath()) ('opsis-physical-acceptance-' + [Guid]::NewGuid().ToString('N') + '.json')
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $out -Encoding UTF8
Write-Host ('Report: ' + $out)

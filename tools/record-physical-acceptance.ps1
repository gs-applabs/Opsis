# Record operator observations only. No installation, elevation, OS changes or
# execution of the selected binary. Run only after separately authorized tests.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Windows is required.' }
Write-Host 'OPSIS G01/G15 physical acceptance recorder (read-only except report).'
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
$observations = [ordered]@{}
foreach ($key in $checks.Keys) {
    do {
        $answer = (Read-Host ($checks[$key] + ' [P=observed pass, F=observed fail, S=skip]')).Trim().ToUpperInvariant()
    } while ($answer -notin @('P','F','S'))
    if ($answer -eq 'P' -and $null -eq $identity) { Write-Host 'No tested binary identity; recorded SKIP.'; $answer = 'S' }
    $observations[$key] = @{ result = @{ P='PASS'; F='FAIL'; S='NOT_TESTED' }[$answer]; evidence = 'operator observation' }
}
$report = [ordered]@{
    schema = 1; kind = 'manual-physical-acceptance'; createdUtc = [DateTime]::UtcNow.ToString('o')
    osVersion = [Environment]::OSVersion.Version.ToString(); binary = $identity
    observations = $observations; automaticCertification = $false
    note = 'Manual observations only; no OS configuration or binary was changed by this recorder. No final release certification.'
}
$out = Join-Path ([IO.Path]::GetTempPath()) ('opsis-physical-acceptance-' + [Guid]::NewGuid().ToString('N') + '.json')
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $out -Encoding UTF8
Write-Host ('Report: ' + $out)

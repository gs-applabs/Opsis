# Disposable GitHub Windows runner only. One real previous installation is
# upgraded by the candidate setup: first with an injected file failure that must
# roll back to the previous release, then with a setup process killed in the middle
# of the file copy (no code of setup runs afterwards, as after a power loss: the
# next setup has to recover the previous release from the durable recovery copy),
# then successfully. No previous uninstaller
# is executed; only the uninstaller written by the candidate removes the result.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$CandidateSetup,
    [Parameter(Mandatory)][string]$PublishDirectory,
    [Parameter(Mandatory)][string]$PreviousSetup,
    [Parameter(Mandatory)][string]$PreviousVersion,
    [Parameter(Mandatory)][string]$EvidenceDirectory,
    [switch]$RequireCoreVideos,
    [ValidatePattern('^\d+\.\d+\.\d+\.\d+$')][string]$CandidateVersion = '3.0.0.3600',
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedIntroSha256 = '35a74f4e3752d8f899742c9ca7f6e726770a3d09953492f10ac9eb125f69e539'
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or !$env:RUNNER_TEMP) { throw 'Restricted to a disposable CI runner' }
if ($env:OPSIS_APPDATA) { throw 'The upgrade matrix needs the normal user profile of the runner' }

$version = $CandidateVersion
$introSha = $ExpectedIntroSha256
if ([version]$PreviousVersion -ge [version]$version) { throw 'Expected an older baseline version' }
$vi = (Get-Item -LiteralPath $CandidateSetup).VersionInfo
$fixed = '{0}.{1}.{2}.{3}' -f $vi.FileMajorPart,$vi.FileMinorPart,$vi.FileBuildPart,$vi.FilePrivatePart
if ($fixed -ne $version) { throw 'Candidate setup version does not match test target' }
if ((Get-Item (Join-Path $PublishDirectory 'Opsis.exe')).VersionInfo.FileVersion -ne $version) { throw 'Candidate payload version does not match test target' }
$key = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{A9E8F765-1234-4567-89AB-CDEF01234567}_is1'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$shortcut = Join-Path $env:PUBLIC 'Desktop\Opsis - Desktop Customization.lnk'
$tag = $PreviousVersion
$target = Join-Path $env:RUNNER_TEMP "Opsis-matrix-$tag"
$aside = Join-Path $env:RUNNER_TEMP "Opsis-matrix-aside-$tag"
$roaming = Join-Path $env:APPDATA 'Opsis'
$local = Join-Path $env:LOCALAPPDATA 'Opsis'
$publish = (Resolve-Path -LiteralPath $PublishDirectory).Path.TrimEnd('\')
New-Item -ItemType Directory -Force $EvidenceDirectory, $aside | Out-Null
$evidence = (Resolve-Path -LiteralPath $EvidenceDirectory).Path

function Get-Tree([string]$root) {
    $map = @{}
    if (!(Test-Path -LiteralPath $root)) { return $map }
    $full = (Get-Item -LiteralPath $root).FullName.TrimEnd('\')
    foreach ($file in Get-ChildItem -LiteralPath $full -Recurse -File -Force) {
        $name = $file.FullName.Substring($full.Length + 1)
        # the WebView2 profile belongs to a browser process that may still hold its cache files open: record presence only
        if ($name -match '^WebView2\\') { $map[$name] = 'volatile-webview2-profile'; continue }
        $map[$name] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    return $map
}
function Assert-SameTree($before, $after, [string]$what) {
    $differences = @(
        foreach ($name in $before.Keys) {
            if (!$after.ContainsKey($name)) { "missing $name" } elseif ($after[$name] -ne $before[$name]) { "changed $name" }
        }
        foreach ($name in $after.Keys) { if (!$before.ContainsKey($name)) { "added $name" } }
    )
    if ($differences.Count -gt 0) { throw "$what differs ($($differences.Count)): $(($differences | Select-Object -First 15) -join '; ')" }
}
function Get-Registration {
    $r = Get-ItemProperty -LiteralPath $key
    return (@($r.DisplayName, $r.DisplayVersion, $r.InstallLocation, $r.UninstallString) -join '|')
}
function Get-RunValue { return (Get-ItemProperty -LiteralPath $runKey -ErrorAction SilentlyContinue).Opsis }
function Invoke-Setup([string]$file, [string]$name, [string]$extra, [bool]$success) {
    $log = Join-Path $evidence "matrix-$tag-$name.log"
    $arguments = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LANG=english /DIR="' + $target + '" /LOG="' + $log + '" ' + $extra
    $p = Start-Process -FilePath $file -ArgumentList $arguments -PassThru
    if (!$p.WaitForExit(600000)) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue; throw "Setup timed out: $name" }
    Write-Host "Setup $tag $name exit code $($p.ExitCode)"
    if (($p.ExitCode -eq 0) -ne $success) {
        if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 60 | Write-Host }
        throw "Unexpected setup exit code: $name $($p.ExitCode)"
    }
    return $log
}

function Read-SharedText([string]$path) {
    if (!(Test-Path -LiteralPath $path)) { return '' }
    try {
        $fs = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
        try { return (New-Object IO.StreamReader($fs)).ReadToEnd() } finally { $fs.Dispose() }
    } catch { return '' }
}
# Starts the candidate setup and kills the whole process tree as soon as the log
# shows that the payload copy has begun (Opsis.exe and Opsis.scr are replaced,
# Opsis.dll is being written). Nothing of setup runs after that.
function Invoke-KilledSetup([string]$file, [string]$name) {
    $log = Join-Path $evidence "matrix-$tag-$name.log"
    $arguments = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LANG=english /DIR="' + $target + '" /LOG="' + $log + '" /NOCLOSEAPPLICATIONS'
    $p = Start-Process -FilePath $file -ArgumentList $arguments -PassThru
    $deadline = (Get-Date).AddMinutes(8)
    $reached = $false
    while ((Get-Date) -lt $deadline) {
        if ($p.HasExited) { break }
        if ((Read-SharedText $log) -match '(?m)Dest filename:\s+.*\\Opsis\.dll\s*$') { $reached = $true; break }
        Start-Sleep -Milliseconds 15
    }
    if (!$reached) { throw "Setup ended (exited=$($p.HasExited)) before the kill point was reached: $name" }
    & taskkill.exe /F /T /PID $p.Id | Out-Null
    # The extracted setup process is a child; make sure nothing of this setup is left.
    Get-CimInstance Win32_Process -Filter "Name LIKE '%.tmp' OR Name LIKE 'OpsisSetup%'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -like "*$name*" } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    $null = $p.WaitForExit(30000)
    Start-Sleep -Seconds 2
    Write-Host "Setup $tag $name killed in the middle of the file copy"
    return $log
}

if (Test-Path -LiteralPath $key) { throw 'Unexpected pre-existing installation registration' }
if (Test-Path -LiteralPath $target) { throw 'Matrix target must be fresh' }
foreach ($pair in @(@($roaming, 'roaming'), @($local, 'local'))) {
    if (Test-Path -LiteralPath $pair[0]) { Move-Item -LiteralPath $pair[0] -Destination (Join-Path $aside $pair[1]) }
}
try {
    $null = Invoke-Setup $PreviousSetup '01-previous-install' '/TASKS="autostart,desktopicon"' $true
    if ((Get-ItemProperty -LiteralPath $key).DisplayVersion -ne $PreviousVersion -or
        (Get-Item (Join-Path $target 'Opsis.exe')).VersionInfo.FileVersion -ne $PreviousVersion) { throw 'Unexpected previous installation identity' }
    if (!(Get-RunValue) -or !(Test-Path -LiteralPath $shortcut)) { throw 'Previous installation did not record the selected tasks' }

    # The user's own data, in the real profile, with non-default saved choices.
    New-Item -ItemType Directory -Force $roaming, $local | Out-Null
    $seed = Join-Path $evidence "matrix-$tag-settings-seed.json"
    $seedJson = [ordered]@{
        schemaVersion = 2; GridSnap = $true; SnapThreshold = 23; GridSize = 27; ThemeMode = 'Light'; Language = 'el'
        WindowOpacity = 0.85; DarkIntensity = 0.7; UiScalePercent = 125; CardFontScalePercent = 150; PauseCpuAbove = 77
        WallpaperPerformanceMode = 'High'; ZoneExcludedApps = @('vmplayer'); DisabledPluginIds = @('vm.disabled')
        PerfFeatureTier = @{ Wallpaper = 'Low' }; ContainerMonitorLayouts = @{ 'vm-monitor' = 'vm-layout' }
        QuickHideExtraKept = @('VM kept icon'); WidgetsThemeMode = 'Windows'; WidgetDefaultWidth = 333; AutoTileGap = 11
        RestoreLastSession = $false; UpdateCheckEnabled = $false; DesktopMenuEnabled = $false; UseNativeContainers = $true
    } | ConvertTo-Json -Depth 6
    [IO.File]::WriteAllText($seed, $seedJson, (New-Object Text.UTF8Encoding($false)))
    Copy-Item -LiteralPath $seed -Destination (Join-Path $roaming 'settings.json') -Force
    '{"vmFixture":"containers layout, setup must not rewrite it"}' | Set-Content -LiteralPath (Join-Path $roaming 'containers-native.json')
    # The existing tree comparisons must cover the pending Windows guard, too.
    $guardDir = Join-Path $roaming 'RecoveryHub'
    New-Item -ItemType Directory -Force $guardDir | Out-Null
    $guard = Join-Path $guardDir 'update-guard.json'
    $guardSeed = [ordered]@{
        Schema=1; LastApprovedFingerprint='Build=26300;UBR=10075;Display=26H2;Lab=fixture'
        PendingFingerprint='Build=26300;UBR=10248;Display=26H2;Lab=fixture'
        LastApprovedShellStamp=('A' * 64); PendingShellStamp=('B' * 64)
        DetectedUtc='2026-12-09T08:31:14Z'; LastSnapshotId='fixture'
    } | ConvertTo-Json -Compress
    [IO.File]::WriteAllText($guard, $guardSeed, (New-Object Text.UTF8Encoding($false)))
    'personal roaming note' | Set-Content -LiteralPath (Join-Path $roaming 'vm-user-note.txt')
    'personal local data' | Set-Content -LiteralPath (Join-Path $local 'vm-user-local.txt')
    'preserve unowned installed file' | Set-Content -LiteralPath (Join-Path $target 'vm-user-preserve.txt')

    $installed = Get-Tree $target
    $roamingBefore = Get-Tree $roaming
    $localBefore = Get-Tree $local
    $registration = Get-Registration
    $runValue = Get-RunValue

    # Injected failure: another process keeps one late, ordinary payload file
    # open without write sharing. Setup has replaced earlier files by then.
    $lockName = $installed.Keys |
        Where-Object { $_ -notmatch '\.(exe|dll|chm|scr)$' -and $_ -notmatch '^(unins|vm-user)' -and (Test-Path -LiteralPath (Join-Path $publish $_) -PathType Leaf) } |
        Sort-Object | Select-Object -Last 1
    if (!$lockName) { throw 'No common payload file available for failure injection' }
    Write-Host "Injected lock: $lockName"
    $stream = [IO.File]::Open((Join-Path $target $lockName), [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try { $failedLog = Invoke-Setup $CandidateSetup '02-injected-failure' '/NOCLOSEAPPLICATIONS' $false }
    finally { $stream.Dispose() }
    if (!(Select-String -LiteralPath $failedLog -Pattern 'OPSIS upgrade recovery copy verified' -SimpleMatch -Quiet)) { throw 'No verified recovery copy before the failed update' }
    $match = Select-String -LiteralPath $failedLog -Pattern 'OPSIS rollback restored (\d+) previous files; (\d+) failures' | Select-Object -Last 1
    if (!$match) { Get-Content -LiteralPath $failedLog -Tail 60 | Write-Host; throw 'Rollback did not run after the failed update' }
    $restored = [int]$match.Matches[0].Groups[1].Value
    if ($restored -lt 1 -or [int]$match.Matches[0].Groups[2].Value -ne 0) { throw "Rollback result: $($match.Line)" }
    Assert-SameTree $installed (Get-Tree $target) 'Installation folder after rollback'
    Assert-SameTree $roamingBefore (Get-Tree $roaming) 'Roaming user data after rollback'
    Assert-SameTree $localBefore (Get-Tree $local) 'Local user data after rollback'
    if ((Get-Registration) -ne $registration -or (Get-RunValue) -ne $runValue -or !(Test-Path -LiteralPath $shortcut)) { throw 'Registration, startup choice or shortcut changed by a failed update' }
    Write-Host "PASS failed update from $PreviousVersion restored $restored files; installation, registration and user data identical"

    # Killed setup: the folder is left half updated and nothing of setup can run.
    $killedLog = Invoke-KilledSetup $CandidateSetup '02b-killed-mid-copy'
    $mid = Get-Tree $target
    $publishTree = Get-Tree $publish
    $replacedNow = @($publishTree.Keys | Where-Object { $mid.ContainsKey($_) -and $mid[$_] -eq $publishTree[$_] -and $installed[$_] -ne $publishTree[$_] })
    $stillOld = @($publishTree.Keys | Where-Object { $installed.ContainsKey($_) -and $mid[$_] -eq $installed[$_] -and $installed[$_] -ne $publishTree[$_] })
    if ($replacedNow.Count -lt 1 -or $stillOld.Count -lt 1) { throw "The kill did not leave a mixed installation (replaced $($replacedNow.Count), still previous $($stillOld.Count))" }
    $journal = Join-Path $target 'upgrade-recovery\journal.txt'
    if (!(Test-Path -LiteralPath $journal) -or !(Test-Path -LiteralPath (Join-Path $target 'upgrade-recovery\touched.txt'))) { throw 'A killed setup left no committed recovery journal' }
    if ((Get-Registration) -ne $registration) { throw 'A killed setup changed the registration' }
    Assert-SameTree $roamingBefore (Get-Tree $roaming) 'Roaming user data after the killed setup'
    Assert-SameTree $localBefore (Get-Tree $local) 'Local user data after the killed setup'
    Write-Host "Killed setup left a mixed folder: $($replacedNow.Count) new files, $($stillOld.Count) previous files"

    # The next setup recovers the previous release first. A failing update (same
    # injected lock) then proves that the folder is byte-identical to the
    # previous release: recovery restored every replaced file and removed
    # every file the killed run had created.
    $stream = [IO.File]::Open((Join-Path $target $lockName), [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try { $recoveryLog = Invoke-Setup $CandidateSetup '02c-recover-then-fail' '/NOCLOSEAPPLICATIONS' $false }
    finally { $stream.Dispose() }
    $rec = Select-String -LiteralPath $recoveryLog -Pattern 'OPSIS interrupted upgrade recovery: restored (\d+) previous files; (\d+) failures; (\d+) new files removed' | Select-Object -Last 1
    if (!$rec -or [int]$rec.Matches[0].Groups[1].Value -lt 1 -or [int]$rec.Matches[0].Groups[2].Value -ne 0) { Get-Content -LiteralPath $recoveryLog -Tail 60 | Write-Host; throw 'The interrupted update was not recovered' }
    $recoveredFiles = [int]$rec.Matches[0].Groups[1].Value
    $recoveredRemoved = [int]$rec.Matches[0].Groups[3].Value
    Assert-SameTree $installed (Get-Tree $target) 'Installation folder after recovery of a killed setup'
    if (Test-Path -LiteralPath (Join-Path $target 'upgrade-recovery')) { throw 'Recovery area left behind after recovery and rollback' }
    Assert-SameTree $roamingBefore (Get-Tree $roaming) 'Roaming user data after recovery'
    Assert-SameTree $localBefore (Get-Tree $local) 'Local user data after recovery'
    if ((Get-Registration) -ne $registration -or (Get-RunValue) -ne $runValue -or !(Test-Path -LiteralPath $shortcut)) { throw 'Registration, startup choice or shortcut changed by recovery' }
    Write-Host "PASS killed setup from $PreviousVersion recovered $recoveredFiles files, removed $recoveredRemoved new files; installation byte-identical to the previous release"

    # The same update, retried without the external lock. No /TASKS: the
    # previous choices have to be reused.
    $upgradeLog = Invoke-Setup $CandidateSetup '03-upgrade' '' $true
    if (Select-String -LiteralPath $upgradeLog -Pattern 'OPSIS rollback' -SimpleMatch -Quiet) { throw 'Successful update ran rollback' }
    if (Test-Path -LiteralPath (Join-Path $target 'upgrade-recovery')) { throw 'Recovery area left behind after a successful update' }
    $record = Get-ItemProperty -LiteralPath $key
    if ($record.DisplayVersion -ne $version -or (Get-Item (Join-Path $target 'Opsis.exe')).VersionInfo.FileVersion -ne $version -or
        [IO.Path]::GetFullPath($record.InstallLocation).TrimEnd('\') -ne $target) { throw 'Upgraded identity mismatch' }
    $payload = Get-Tree $publish
    $after = Get-Tree $target
    foreach ($name in $payload.Keys) {
        if ($after[$name] -ne $payload[$name]) { throw "Upgraded file differs from the candidate publish output: $name" }
    }
    if ($RequireCoreVideos) {
        python tools/wallpaper/stage-core-videos.py --publish $target --ledger 'docs/history/r41-merge-03/maintenance-3620-3645/docs/OPSIS-APPROVED-SEASONAL-R5.json' --weather-ledger 'addons/opsis-100/authoring/weather-2026-12-08/approved-videos.json' --additions-ledger 'tools/wallpaper/approved-core-additions.json'
        if ($LASTEXITCODE -ne 0) { throw 'Upgraded core video bytes differ from approved media' }
        dotnet run --project tests/Opsis.ExperienceSmoke/Opsis.ExperienceSmoke.csproj -c Release -- --verify-builtin-video-gallery $target
        if ($LASTEXITCODE -ne 0) { throw 'Upgraded gallery cannot discover core videos' }
    }
    $previousOnly = @($installed.Keys | Where-Object { !$payload.ContainsKey($_) -and $_ -notmatch '^(unins|vm-user)' -and $_ -ne 'Opsis.scr' } | Sort-Object)
    if ($after['vm-user-preserve.txt'] -ne $installed['vm-user-preserve.txt']) { throw 'Unowned installed file altered' }
    if (Get-ChildItem -LiteralPath $target -Recurse -File -Filter 'OpsisContainers.*') { throw 'Obsolete engine present after upgrade' }
    if ((Get-RunValue) -ne ('"' + (Join-Path $target 'Opsis.exe') + '" --background') -or !(Test-Path -LiteralPath $shortcut)) { throw 'Previous startup or shortcut choice lost' }
    $roamingAfter = Get-Tree $roaming
    foreach ($name in $roamingBefore.Keys) {
        if ($name -ne 'settings.json' -and $roamingAfter[$name] -ne $roamingBefore[$name]) { throw "Roaming user file altered by upgrade: $name" }
    }
    Assert-SameTree $localBefore (Get-Tree $local) 'Local user data after upgrade'
    # settings.json may be rewritten by the new executable (desktop-menu choice):
    # every saved value must survive that write and one more load/save.
    dotnet run --project tests/Opsis.ExperienceSmoke/Opsis.ExperienceSmoke.csproj -c Release -- --verify-upgraded-settings $seed (Join-Path $roaming 'settings.json')
    if ($LASTEXITCODE -ne 0) { throw 'Saved settings not preserved' }

    if ((Get-FileHash -LiteralPath (Join-Path $target 'assets\intro\intro.mp4') -Algorithm SHA256).Hash -ne $introSha) { throw 'Installed intro differs from the approved bytes' }
    $intro = Start-Process -FilePath (Join-Path $target 'Opsis.exe') -ArgumentList '--installer-intro english' -PassThru
    if (!$intro.WaitForExit(90000)) { Stop-Process -Id $intro.Id -Force; throw 'Installer intro player did not close' }
    if ($intro.ExitCode -ne 0) { throw "Installer intro player exit code $($intro.ExitCode)" }

    $roamingUpgraded = Get-Tree $roaming
    $uninstaller = @(Get-ChildItem -LiteralPath $target -Filter 'unins*.exe')
    if ($uninstaller.Count -ne 1) { throw 'Expected one uninstaller after upgrade' }
    $p = Start-Process -FilePath $uninstaller[0].FullName -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru
    if (!$p.WaitForExit(300000)) { Stop-Process -Id $p.Id -Force; throw 'Uninstall timeout' }
    if ($p.ExitCode -ne 0 -or (Test-Path -LiteralPath (Join-Path $target 'Opsis.exe')) -or (Test-Path -LiteralPath $key) -or (Get-RunValue)) { throw 'Uninstall of the upgraded installation failed' }
    foreach ($name in $roamingBefore.Keys) {
        if ((Get-FileHash -LiteralPath (Join-Path $roaming $name) -Algorithm SHA256).Hash -ne $roamingUpgraded[$name]) { throw "Uninstall altered user data: $name" }
    }
    # Every local file the user had must be byte-identical. The installer-intro step above runs the real player, which creates a browser cache
    # under WebView2\ (and its processes may still write to it): only new files there are expected; nothing else may appear.
    $localAfter = Get-Tree $local
    foreach ($name in $localBefore.Keys) {
        if ($localAfter[$name] -ne $localBefore[$name]) { throw "Uninstall altered local user data: $name" }
    }
    $unexpectedLocal = @($localAfter.Keys | Where-Object { !$localBefore.ContainsKey($_) -and $_ -notmatch '^WebView2\\' })
    if ($unexpectedLocal.Count -gt 0) { throw "Unexpected local files after uninstall: $(($unexpectedLocal | Select-Object -First 10) -join '; ')" }
    if ((Get-FileHash -LiteralPath (Join-Path $target 'vm-user-preserve.txt') -Algorithm SHA256).Hash -ne $installed['vm-user-preserve.txt']) { throw 'Uninstall altered an unowned file' }

    if ($RequireCoreVideos) {
        if (Get-ChildItem -LiteralPath (Join-Path $target 'wallpapers/builtin-video') -Recurse -File -ErrorAction SilentlyContinue) { throw 'Uninstall left owned built-in videos' }
        $target = Join-Path $env:RUNNER_TEMP "Opsis-matrix-$tag-core-fresh"
        if (Test-Path -LiteralPath $target) { throw 'Fresh candidate target already exists' }
        $null = Invoke-Setup $CandidateSetup '04-fresh-core-install' '/TASKS=""' $true
        if ((Get-ItemProperty -LiteralPath $key).DisplayVersion -ne $version) { throw 'Fresh candidate identity mismatch' }
        python tools/wallpaper/stage-core-videos.py --publish $target --ledger 'docs/history/r41-merge-03/maintenance-3620-3645/docs/OPSIS-APPROVED-SEASONAL-R5.json' --weather-ledger 'addons/opsis-100/authoring/weather-2026-12-08/approved-videos.json' --additions-ledger 'tools/wallpaper/approved-core-additions.json'
        if ($LASTEXITCODE -ne 0) { throw 'Fresh installation lacks exact built-in video payload' }
        dotnet run --project tests/Opsis.ExperienceSmoke/Opsis.ExperienceSmoke.csproj -c Release -- --verify-builtin-video-gallery $target
        if ($LASTEXITCODE -ne 0) { throw 'Fresh installation gallery cannot discover core videos' }
        if (Test-Path (Join-Path $target 'wallpapers/packs/opsis-100')) { throw 'Fresh core build unexpectedly installs a legacy addon pack' }
        Get-Content -LiteralPath (Join-Path $target 'wallpapers/builtin-video/inventory.json') -Raw | Set-Content -LiteralPath (Join-Path $evidence 'fresh-core-video-inventory.json') -Encoding utf8
        $uninstaller = @(Get-ChildItem -LiteralPath $target -Filter 'unins*.exe')
        if ($uninstaller.Count -ne 1) { throw 'Fresh core install must have one uninstaller' }
        $p = Start-Process -FilePath $uninstaller[0].FullName -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru
        if (!$p.WaitForExit(300000)) { Stop-Process -Id $p.Id -Force; throw 'Fresh core uninstall timeout' }
        if ($p.ExitCode -ne 0 -or (Test-Path -LiteralPath $key) -or (Get-ChildItem -LiteralPath (Join-Path $target 'wallpapers/builtin-video') -Recurse -File -ErrorAction SilentlyContinue)) { throw 'Fresh core uninstall incomplete' }
    }
    [ordered]@{
        passed = $true; previousVersion = $PreviousVersion; candidateVersion = $version
        builtInVideos = $(if ($RequireCoreVideos) {'fresh and upgrade verified'} else {'not in test scope'})
        previousSetupSha256 = (Get-FileHash -LiteralPath $PreviousSetup -Algorithm SHA256).Hash.ToLowerInvariant()
        candidateSetupSha256 = (Get-FileHash -LiteralPath $CandidateSetup -Algorithm SHA256).Hash.ToLowerInvariant()
        injectedFailure = $lockName; restoredFiles = $restored; rollback = 'pass'; killedSetupRecovery = 'pass'; recoveredFiles = $recoveredFiles; recoveredNewFilesRemoved = $recoveredRemoved; explorerDll = $(if ($payload.ContainsKey('OpsisExplorer.dll')) { $payload['OpsisExplorer.dll'].ToLowerInvariant() } else { 'classic-menu build: not shipped' }); upgrade = 'pass'; settings = 'pass'; intro = 'pass'; uninstall = 'pass'
        previousOnlyFilesLeftInPlace = $previousOnly
        scope = 'setup failure rollback and recovery after a setup process killed in the middle of the file copy, on a disposable runner. A real power loss is not simulated: it differs by unflushed file data, which the next setup detects through the SHA-256 manifest of the recovery copy and refuses (fail closed) instead of restoring unverified bytes'
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $evidence "matrix-$tag.json") -Encoding utf8
    Write-Host "PASS upgrade matrix $PreviousVersion -> $version; previous-only files left: $($previousOnly -join ', ')"
}
finally {
    foreach ($pair in @(@($roaming, 'roaming'), @($local, 'local'))) {
        if (Test-Path -LiteralPath $pair[0]) { Remove-Item -LiteralPath $pair[0] -Recurse -Force -ErrorAction SilentlyContinue }
        $saved = Join-Path $aside $pair[1]
        if (Test-Path -LiteralPath $saved) { Move-Item -LiteralPath $saved -Destination $pair[0] -ErrorAction SilentlyContinue }
    }
}

# Disposable GitHub Windows runner only. One real previous installation is
# upgraded by the candidate setup: first with an injected file failure that must
# roll back to the previous release, then successfully. No previous uninstaller
# is executed; only the uninstaller written by the candidate removes the result.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$CandidateSetup,
    [Parameter(Mandatory)][string]$PublishDirectory,
    [Parameter(Mandatory)][string]$PreviousSetup,
    [Parameter(Mandatory)][string]$PreviousVersion,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or !$env:RUNNER_TEMP) { throw 'Restricted to a disposable CI runner' }
if ($env:OPSIS_APPDATA) { throw 'The upgrade matrix needs the normal user profile of the runner' }

$version = '3.0.0.3600'
$introSha = '085ea37f65ddbd865fbb33a88ce810eb0047d417a62397e719625ae4789317e3'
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
        $map[$file.FullName.Substring($full.Length + 1)] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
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
    [ordered]@{
        schemaVersion = 2; GridSnap = $true; SnapThreshold = 23; GridSize = 27; ThemeMode = 'Light'; Language = 'el'
        WindowOpacity = 0.85; DarkIntensity = 0.7; UiScalePercent = 125; CardFontScalePercent = 150; PauseCpuAbove = 77
        WallpaperPerformanceMode = 'High'; ZoneExcludedApps = @('vmplayer'); DisabledPluginIds = @('vm.disabled')
        PerfFeatureTier = @{ Wallpaper = 'Low' }; ContainerMonitorLayouts = @{ 'vm-monitor' = 'vm-layout' }
        QuickHideExtraKept = @('VM kept icon'); WidgetsThemeMode = 'Windows'; WidgetDefaultWidth = 333; AutoTileGap = 11
        RestoreLastSession = $false; UpdateCheckEnabled = $false; DesktopMenuEnabled = $false; UseNativeContainers = $true
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $seed -Encoding utf8NoBOM
    Copy-Item -LiteralPath $seed -Destination (Join-Path $roaming 'settings.json') -Force
    '{"vmFixture":"containers layout, setup must not rewrite it"}' | Set-Content -LiteralPath (Join-Path $roaming 'containers-native.json')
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

    # The same update, retried without the external lock. No /TASKS: the
    # previous choices have to be reused.
    $upgradeLog = Invoke-Setup $CandidateSetup '03-upgrade' '' $true
    if (Select-String -LiteralPath $upgradeLog -Pattern 'OPSIS rollback' -SimpleMatch -Quiet) { throw 'Successful update ran rollback' }
    $record = Get-ItemProperty -LiteralPath $key
    if ($record.DisplayVersion -ne $version -or (Get-Item (Join-Path $target 'Opsis.exe')).VersionInfo.FileVersion -ne $version -or
        [IO.Path]::GetFullPath($record.InstallLocation).TrimEnd('\') -ne $target) { throw 'Upgraded identity mismatch' }
    $payload = Get-Tree $publish
    $after = Get-Tree $target
    foreach ($name in $payload.Keys) {
        if ($after[$name] -ne $payload[$name]) { throw "Upgraded file differs from the candidate publish output: $name" }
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

    if ((Get-FileHash -LiteralPath (Join-Path $target 'assets\intro\intro.webm') -Algorithm SHA256).Hash -ne $introSha) { throw 'Installed intro differs from the approved bytes' }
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

    [ordered]@{
        passed = $true; previousVersion = $PreviousVersion; candidateVersion = $version
        previousSetupSha256 = (Get-FileHash -LiteralPath $PreviousSetup -Algorithm SHA256).Hash.ToLowerInvariant()
        candidateSetupSha256 = (Get-FileHash -LiteralPath $CandidateSetup -Algorithm SHA256).Hash.ToLowerInvariant()
        injectedFailure = $lockName; restoredFiles = $restored; rollback = 'pass'; upgrade = 'pass'; settings = 'pass'; intro = 'pass'; uninstall = 'pass'
        previousOnlyFilesLeftInPlace = $previousOnly
        scope = 'setup failure rollback on a disposable runner; power loss or a killed setup process is not covered'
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

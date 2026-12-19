# Shared real executable lifecycle acceptance; Windows PowerShell 5.1 compatible.
param([ValidateSet('Native','Widgets','All')][string]$Mode = 'All')
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or -not $env:RUNNER_TEMP) { throw 'Disposable GitHub Windows VM only' }
if (-not (Test-Path publish/Opsis.exe)) { throw 'Published OPSIS missing' }
# Windows PowerShell 5.1 Set-Content emits a BOM, unlike pwsh.
# Portable widget JSON uses raw UTF-8 bytes; preserve the real parser's strict checks.
function Write-FixtureJson {
  param([Parameter(ValueFromPipeline=$true,Mandatory=$true)][string]$Json,
        [Parameter(Mandatory=$true)][string]$LiteralPath)
  process { [System.IO.File]::WriteAllText($LiteralPath, $Json, [System.Text.UTF8Encoding]::new($false)) }
}
$measurements = @()
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class OpsisLifecycleCounters {
    [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr process, uint flags);
}
'@
function Wait-ObservedExit {
  param([System.Diagnostics.Process]$Process,[string]$Case,[int]$Pass)
  $clock = [Diagnostics.Stopwatch]::StartNew()
  $peak = 0L; $peakPrivate = 0L; $peakHandles = 0; $peakGdi = 0; $peakUser = 0; $cpuMs = $null; $sampleCount = 0
  while (!$Process.HasExited) {
    if ($clock.Elapsed.TotalSeconds -ge 90) {
      Stop-Process -Id $Process.Id -Force -ErrorAction SilentlyContinue
      throw "$Case startup timeout"
    }
    try {
      $Process.Refresh()
      $peak = [Math]::Max($peak,[long]$Process.WorkingSet64)
      $peakHandles = [Math]::Max($peakHandles,[int]$Process.HandleCount)
      $peakPrivate = [Math]::Max($peakPrivate,[long]$Process.PrivateMemorySize64)
      $peakGdi = [Math]::Max($peakGdi,[int][OpsisLifecycleCounters]::GetGuiResources($Process.Handle,0))
      $peakUser = [Math]::Max($peakUser,[int][OpsisLifecycleCounters]::GetGuiResources($Process.Handle,1))
      $cpuMs = $Process.TotalProcessorTime.TotalMilliseconds
      $sampleCount++
    } catch {}
    Start-Sleep -Milliseconds 100
  }
  $clock.Stop()
  [pscustomobject]@{ case=$Case; pass=$Pass; pid=$Process.Id; durationMs=$clock.Elapsed.TotalMilliseconds;
    observedPeakWorkingSetBytes=$peak; observedPeakPrivateBytes=$peakPrivate; observedPeakHandles=$peakHandles;
    observedPeakGdiObjects=$peakGdi; observedPeakUserObjects=$peakUser; sampleCount=$sampleCount;
    lastObservedCpuMs=$cpuMs; exitCode=$Process.ExitCode }
}
try {
if ($Mode -in @('Native','All')) {
$env:OPSIS_APPDATA = Join-Path $env:RUNNER_TEMP 'Opsis-NativeOnly-Vm'
New-Item -ItemType Directory -Path $env:OPSIS_APPDATA -Force | Out-Null
$report = Join-Path $env:OPSIS_APPDATA 'native-only-report.txt'
$exe = (Resolve-Path 'publish/Opsis.exe').Path
# Run twenty times to catch false crash counters and verify the saved
# startup choice, not only the command-line override.
$settings = Join-Path $env:OPSIS_APPDATA 'settings.json'
@{ schemaVersion = 2; ContainersOnlyStartup = $true; ReducedStartup = $false; UseNativeContainers = $true; PluginsEnabled = $true; StartWallpaperWithWindows = $true; ThemeMode = 'Dark' } |
  ConvertTo-Json | Write-FixtureJson -LiteralPath $settings
foreach ($pass in 1..20) {
  Remove-Item -LiteralPath $report -ErrorAction SilentlyContinue
  $flags = if ($pass -eq 1) { '--containers-only ' } else { '' }
  $p = Start-Process -FilePath $exe -ArgumentList ($flags + '--containers-only-vm-report "' + $report + '"') -PassThru
  $measurements += Wait-ObservedExit -Process $p -Case 'native-only' -Pass $pass
  if ($p.ExitCode -ne 0 -or !(Test-Path -LiteralPath $report) -or
      !(Select-String -LiteralPath $report -Pattern 'PASS actual native-only tray startup' -SimpleMatch -Quiet)) { throw "Native-only startup acceptance failed: $pass" }
  $saved = Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json
  if (!$saved.ContainersOnlyStartup -or !$saved.UseNativeContainers -or !$saved.PluginsEnabled -or !$saved.StartWallpaperWithWindows -or $saved.ThemeMode -ne 'Dark' -or
      (Get-Content -LiteralPath (Join-Path $env:OPSIS_APPDATA 'startup_counter.txt') -Raw).Trim() -ne '0') { throw 'Native-only exit changed saved preferences or crash counter' }
  Write-Host "PASS native-only saved startup and clean exit: $pass"
}
Remove-Item Env:OPSIS_APPDATA -ErrorAction SilentlyContinue
}
if ($Mode -in @('Widgets','All')) {
$env:OPSIS_APPDATA = Join-Path $env:RUNNER_TEMP 'Opsis-WidgetStartup-Vm'
$designs = Join-Path $env:OPSIS_APPDATA 'widget-designs'
New-Item -ItemType Directory -Force $designs | Out-Null
foreach ($name in @('Startup Clock','Startup Text','Unselected')) {
  @{ Schema=1; Name=$name; Binding= $(if ($name -eq 'Startup Clock') {'Clock'} else {'Text'}); Text='Fixture'; AccentHex='#00D2FF'; FontSize=24; Width=330; Height=135 } |
    ConvertTo-Json | Write-FixtureJson -LiteralPath (Join-Path $designs ($name+'.json'))
}
# Real restored visual layouts, not only the original text/clock pair.
@{ Schema=1; Name='Startup Image'; Binding='Text'; Text=''; AccentHex='#00D2FF'; FontSize=24; Width=330; Height=135; WebpBase64='UklGRh4AAABXRUJQVlA4TBEAAAAvB8ABAAdQs840s/+BiOh/AAA=' } |
  ConvertTo-Json -Depth 6 | Write-FixtureJson -LiteralPath (Join-Path $designs 'Startup Image.json')
@{ Schema=1; Name='Startup Shape'; Binding='Text'; Text=''; AccentHex='#00D2FF'; FontSize=24; Width=330; Height=135; Shapes=@(@{Kind='Rectangle';X=5;Y=5;Width=80;Height=40;Fill='#800A141E';Stroke='#FF000000';StrokeWidth=1}) } |
  ConvertTo-Json -Depth 6 | Write-FixtureJson -LiteralPath (Join-Path $designs 'Startup Shape.json')
@{ Schema=1; Name='Startup Histogram'; Binding='RAM'; Text=''; AccentHex='#14283C'; FontSize=24; Width=330; Height=135; BarOrientation='Vertical'; HistogramStart='Left' } |
  ConvertTo-Json -Depth 6 | Write-FixtureJson -LiteralPath (Join-Path $designs 'Startup Histogram.json')
$settings = Join-Path $env:OPSIS_APPDATA 'settings.json'
$report = Join-Path $env:OPSIS_APPDATA 'widget-startup-report.json'
$exe = (Resolve-Path 'publish/Opsis.exe').Path
$pids = @()
foreach ($pass in 1..5) {
  $reduced = $pass -eq 3
  $nativeOnly = $pass -eq 4
  if ($pass -eq 1) {
    @{ schemaVersion=2; ContainersOnlyStartup=$false; ReducedStartup=$false; UseNativeContainers=$false; DeskContainersEnabled=$false; PluginsEnabled=$true; DeferPluginsUntilRequested=$true; RestoreLastSession=$false; StartWallpaperWithWindows=$false; UpdateCheckEnabled=$false; DesktopToolbarEnabled=$false; DesktopMenuEnabled=$false; QuickHideDoubleClickEnabled=$false; UsageAlertsEnabled=$true; StartupCustomWidgets=@('Startup Clock','startup clock','Startup Text','Startup Image','Startup Shape','Startup Histogram','Missing Design'); ThemeMode='Dark' } |
      ConvertTo-Json | Write-FixtureJson -LiteralPath $settings
  } elseif ($pass -ge 3) {
    $saved = Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json
    $saved.ReducedStartup = $reduced
    $saved.DeferPluginsUntilRequested = !$reduced
    $saved.ContainersOnlyStartup = $nativeOnly
    $saved.UseNativeContainers = $nativeOnly
    $saved | ConvertTo-Json -Depth 20 | Write-FixtureJson -LiteralPath $settings
  }
  Remove-Item -LiteralPath $report -ErrorAction SilentlyContinue
  $p = Start-Process -FilePath $exe -ArgumentList ('--background --widgets-startup-vm-report "' + $report + '"') -PassThru
  $measurements += Wait-ObservedExit -Process $p -Case 'widget-mode' -Pass $pass
  if ($p.ExitCode -ne 0 -or !(Test-Path -LiteralPath $report)) { throw "Widget startup diagnostic failed: $pass" }
  $rawReport = Get-Content -LiteralPath $report -Raw
  Write-Host "Widget lifecycle evidence pass=$pass $rawReport"
  $result = $rawReport | ConvertFrom-Json
  $names = @($result.names)
  if ($result.containersOnly -ne $nativeOnly) { throw "Wrong native-only startup state: $pass" }
  if (!$result.keyboardOwnersAbsent) { throw "Unexpected global keyboard owner: $pass" }
  if ($result.pluginDiscoveryStarted -or $result.pluginApprovalActive -or ($result.pluginsDeferred -ne !$nativeOnly)) { throw "Plugin discovery/approval was not deferred: $pass" }
  if ($reduced -or $nativeOnly) {
    if ($names.Count -ne 0 -or $result.allowedMask -ne 0) { throw "Restricted startup admitted optional widgets/services: $pass" }
    if ($nativeOnly -and (!$result.nativeHost -or !$result.minimalOwnersAbsent)) { throw 'Native-only mode lacks its host or admitted optional owners' }
  } elseif ($result.allowedMask -ne 4194303) { throw "Full startup did not restore all 22 admission flags: $pass" }
  if (!$reduced -and !$nativeOnly -and ($names.Count -ne 5 -or ($names -join '|') -ne 'Startup Clock|Startup Histogram|Startup Image|Startup Shape|Startup Text')) { throw "Unexpected restored widgets: $($names -join '|')" }
  if (!$reduced -and !$nativeOnly -and (!$result.liveTransitions -or $result.lifecycleCycles -ne 3 -or $result.pendingSessionReconcile -ne 0)) { throw 'Actual repeated live session owner transitions not certified' }
  if (!$reduced -and !$nativeOnly) { Write-Host "PASS G07 U125 three actual owner suspension/restoration cycles: pass=$pass" }
  if (($reduced -or $nativeOnly) -and $result.liveTransitions) { throw 'Restricted startup ran full session transitions' }
  if ($result.processId -ne $p.Id) { throw 'Wrong process evidence' }
  $pids += $result.processId
  $saved = Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json
  foreach ($expected in @('Startup Clock','Startup Text','Startup Image','Startup Shape','Startup Histogram')) {
    if (!$saved.StartupCustomWidgets.Contains($expected)) { throw "Saved widget preference lost: $expected" }
  }
  if ($saved.ReducedStartup -ne $reduced -or $saved.ContainersOnlyStartup -ne $nativeOnly -or $saved.UseNativeContainers -ne $nativeOnly -or $saved.ThemeMode -ne 'Dark' -or !$saved.UsageAlertsEnabled -or !$saved.PluginsEnabled -or ($saved.DeferPluginsUntilRequested -ne !$reduced)) { throw 'Startup transition changed saved mode, theme, alerts or plugin preferences' }
  if ((Get-Content -LiteralPath (Join-Path $env:OPSIS_APPDATA 'startup_counter.txt') -Raw).Trim() -ne '0') { throw "Startup transition did not exit cleanly: $pass" }
  Write-Host "PASS actual saved widget startup and clean exit: $pass reduced=$reduced nativeOnly=$nativeOnly mask=$($result.allowedMask) names=$($names -join '|')"
}
Remove-Item Env:OPSIS_APPDATA -ErrorAction SilentlyContinue
}
} finally {
  New-Item -ItemType Directory -Force evidence/lifecycle | Out-Null
  $measurements | ConvertTo-Json -Depth 5 | Write-FixtureJson -LiteralPath (Join-Path (Resolve-Path evidence/lifecycle).Path ("process-observations-" + $Mode + ".json"))
  foreach ($folder in @('Opsis-NativeOnly-Vm','Opsis-WidgetStartup-Vm')) {
    $source = Join-Path $env:RUNNER_TEMP $folder
    if (Test-Path $source) {
      $dest = Join-Path 'evidence/lifecycle' $folder
      New-Item -ItemType Directory -Force $dest | Out-Null
      foreach ($name in @('native-only-report.txt','widget-startup-report.json','startup_counter.txt','crash.log')) {
        $item = Join-Path $source $name
        if (Test-Path $item) { Copy-Item -LiteralPath $item -Destination $dest -Force }
      }
      $log = Join-Path $source 'logs/opsis.log'
      if (Test-Path $log) { Copy-Item -LiteralPath $log -Destination $dest -Force; Get-Content -LiteralPath $log -Tail 40 | Write-Host }
    }
  }
  Remove-Item Env:OPSIS_APPDATA -ErrorAction SilentlyContinue
}

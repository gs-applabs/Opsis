# OPSIS AMD final QA - no installation, registry edits, driver changes, elevation or capture.
[CmdletBinding()]
param(
    [ValidateSet('Menu','Inventory','SelfTest','Sample','Record')][string]$Mode='Menu',
    [ValidateSet('3.0.0.3600','3.6.0.3750','3.6.0.3800')][string]$TargetVersion='3.6.0.3800',
    [string]$CandidatePath,
    [ValidatePattern('^[a-fA-F0-9]{64}$')][string]$ExpectedSha256,
    [ValidatePattern('^[a-fA-F0-9]{40}$')][string]$SourceCommit
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
if ($env:OS -ne 'Windows_NT') { throw 'Windows required.' }
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run normally, not as administrator.' }
$manifest=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'gate-matrix.json') -Raw | ConvertFrom-Json
if ($TargetVersion -notin $manifest.supportedVersions) { throw 'Target version not covered by this matrix.' }
function Assert-Local([string]$path) {
    if ($path -notmatch '^[A-Za-z]:\\' -or $path.Substring(3).Contains(':')) { throw 'Absolute local drive path required (no alternate streams).' }
    $full=[IO.Path]::GetFullPath($path)
    if ((New-Object IO.DriveInfo($full.Substring(0,3))).DriveType -ne [IO.DriveType]::Fixed) { throw 'Fixed local drive required.' }
    $parent=$full
    while ($parent) {
        if (Test-Path -LiteralPath $parent) {
            $item=Get-Item -LiteralPath $parent -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked paths refused.' }
        }
        $next=[IO.Path]::GetDirectoryName($parent)
        if ($next -eq $parent) { break }
        $parent=$next
    }
    return $full
}
$base=Assert-Local $PSScriptRoot
$run=Join-Path $base ('RESULTS-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Path $run | Out-Null
$share=Join-Path $run 'share'
New-Item -ItemType Directory -Path $share | Out-Null
$report=[ordered]@{schema=1; kind='OPSIS-AMD-final-qa'; createdUtc=[DateTime]::UtcNow.ToString('o'); target=$TargetVersion; harnessPreparedAgainst=$manifest.preparedAgainst; matrix3750Base=$manifest.matrix3750Base; binary=$null; hardware=$null; selftest=$null; samples=@(); samplesValid=$false; observations=@(); finalCertification=$false; notes=@()}
function Save-Report {
    $report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $share 'amd-qa-report.json') -Encoding UTF8
}
function Read-Cim([string]$class,[string[]]$properties) {
    try { @(Get-CimInstance -ClassName $class -OperationTimeoutSec 10 | Select-Object -Property $properties) }
    catch { $report.notes+=($class + ': unavailable'); @() }
}
function Inventory {
    $display=@()
    try {
        Add-Type -AssemblyName System.Windows.Forms
        $display=@([Windows.Forms.Screen]::AllScreens | ForEach-Object { [ordered]@{width=$_.Bounds.Width;height=$_.Bounds.Height;x=$_.Bounds.X;y=$_.Bounds.Y;primary=$_.Primary} })
    } catch { $report.notes+='Display topology unavailable.' }
    $sdk=@()
    try {
        if (Get-Command dotnet.exe -ErrorAction SilentlyContinue) {
            $sdk=@(& dotnet.exe --list-sdks | ForEach-Object { ($_ -split ' ')[0] })
        }
    } catch { $report.notes+='.NET SDK list unavailable.' }
    $gpu=@(Read-Cim 'Win32_VideoController' @('Name','DriverVersion','VideoProcessor'))
    $report.hardware=[ordered]@{
        os=@(Read-Cim 'Win32_OperatingSystem' @('Caption','Version','BuildNumber','OSArchitecture'))
        cpu=@(Read-Cim 'Win32_Processor' @('Name','NumberOfCores','NumberOfLogicalProcessors'))
        ram=@(Read-Cim 'Win32_ComputerSystem' @('TotalPhysicalMemory'))
        gpu=$gpu
        amdDetected=[bool](@($gpu | Where-Object { $_.Name -match 'AMD|Radeon|Advanced Micro Devices' }).Count -gt 0)
        monitors=$display; dotnetSdks=$sdk
    }
    Write-Host ('AMD adapter reported: ' + $report.hardware.amdDetected)
    $gpu | Format-Table Name,DriverVersion -AutoSize | Out-Host
    Save-Report
}
function Select-Binary {
    $raw=if ($CandidatePath) { $CandidatePath.Trim().Trim('"') } else { (Read-Host 'Full local path of candidate Opsis.exe (blank = skip)').Trim().Trim('"') }
    if (-not $raw) { return $null }
    $path=Assert-Local $raw
    $item=Get-Item -LiteralPath $path
    if ($item.PSIsContainer -or $item.Name -ne 'Opsis.exe') { throw 'Select Opsis.exe.' }
    $vi=$item.VersionInfo
    $fileVersion='{0}.{1}.{2}.{3}' -f $vi.FileMajorPart,$vi.FileMinorPart,$vi.FileBuildPart,$vi.FilePrivatePart
    $productVersion='{0}.{1}.{2}.{3}' -f $vi.ProductMajorPart,$vi.ProductMinorPart,$vi.ProductBuildPart,$vi.ProductPrivatePart
    if ($fileVersion -ne $TargetVersion -or $productVersion -ne $TargetVersion) { throw "Wrong numeric binary versions: $fileVersion / $productVersion" }
    $expected=if ($ExpectedSha256) { $ExpectedSha256 } else { (Read-Host 'Expected EXE SHA256 from trusted build/artifact (not the hash of an unknown file)').Trim() }
    if ($expected -notmatch '^[a-fA-F0-9]{64}$') { throw 'Trusted expected SHA256 required.' }
    $commit=if ($SourceCommit) { $SourceCommit } else { (Read-Host 'Source commit from the trusted artifact/build report (40 hex characters)').Trim() }
    if ($commit -notmatch '^[a-fA-F0-9]{40}$') { throw 'Source commit required.' }
    $actual=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    if ($actual -ne $expected) { throw 'Candidate hash mismatch.' }
    $report.binary=[ordered]@{sha256=$actual;fileVersion=$fileVersion;productVersion=$productVersion;sourceCommit=$commit;provenance='operator-supplied trusted digest/commit; not independently signed by this harness'}
    Save-Report
    return $path
}
function Self-Test {
    if (Get-Process Opsis -ErrorAction SilentlyContinue) { throw 'Close all Opsis instances manually before selftest; no process will be stopped by this tool.' }
    $exe=Select-Binary
    if (-not $exe) { $report.selftest=@{result='NOT_TESTED';reason='no verified binary'}; return }
    if ((Read-Host 'Run the existing headless selftest in a new disposable OPSIS_APPDATA folder? Type RUN').Trim() -cne 'RUN') { $report.selftest=@{result='NOT_TESTED';reason='not authorized'}; return }
    $data=Join-Path $run 'isolated-selftest-profile'
    New-Item -ItemType Directory -Path $data | Out-Null
    $psi=New-Object Diagnostics.ProcessStartInfo
    $psi.FileName=$exe
    $psi.WorkingDirectory=[IO.Path]::GetDirectoryName($exe)
    $psi.Arguments='--run-selftest'
    $psi.UseShellExecute=$false
    foreach ($key in @($psi.EnvironmentVariables.Keys)) {
        if ($key -like 'OPSIS_*') { $psi.EnvironmentVariables.Remove($key) }
    }
    $psi.EnvironmentVariables['OPSIS_APPDATA']=$data
    $report.selftest=@{result='NOT_TESTED';reason='started, report not yet validated'}
    Save-Report
    if ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ne $report.binary.sha256) { throw 'Candidate changed before run.' }
    $p=[Diagnostics.Process]::Start($psi)
    try {
        if (-not $p.WaitForExit(180000)) {
            # Only this exact child is terminated; no other processes are touched.
            $p.Kill()
            $report.selftest=@{result='FAIL';reason='selftest timeout'}
            return
        }
        $code=$p.ExitCode
        $path=Join-Path $data 'selftest-report.json'
        $hashAfter=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
        if ($hashAfter -ne $report.binary.sha256 -or -not (Test-Path -LiteralPath $path)) {
            $report.selftest=@{result='FAIL';exitCode=$code;reason='binary changed or report missing'}
            return
        }
        $null=Assert-Local $path
        if ((Get-Item -LiteralPath $path).Length -gt 262144) { throw 'Selftest report exceeds quota.' }
        $result=Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
        $required=@('HardwareProfile.DetectAndOverrideRoundTrip','AtomicFile.CorruptedFileRecovery','SafeMode.CounterRoundTrip','WallpaperPackages.PreflightAndTransactionalImport')
        $checks=@($result.Checks | Select-Object Name,Passed)
        $good=($code -eq 0 -and $result.Passed -eq $true -and $checks.Count -ge 4)
        foreach ($name in $required) {
            $found=@($checks | Where-Object { $_.Name -ceq $name -and $_.Passed -eq $true })
            if ($found.Count -ne 1) { $good=$false }
        }
        $report.selftest=@{result=$(if($good){'PASS'}else{'FAIL'});exitCode=$code;checks=$checks;scope='existing 4+ headless assertions only; isolated test profile; no final certification'}
    } finally { $p.Dispose(); Save-Report }
}
function Sample-Resources {
    $exe=Select-Binary
    if (-not $exe) { return }
    # Read-only counters for the exact already-running process. No remote
    # injection, HWND enumeration, screenshots, settings or endpoint changes.
    $guiAvailable=$false
    try {
        if (-not ('OpsisQa.GuiCounters' -as [type])) {
            Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace OpsisQa {
    public static class GuiCounters {
        [DllImport("user32.dll", SetLastError=true)]
        public static extern uint GetGuiResources(IntPtr process, uint flags);
    }
}
'@
        }
        $guiAvailable=$true
    } catch { $report.notes+='GDI/USER counters unavailable; null is not zero.' }
    $processes=@(Get-Process Opsis -ErrorAction SilentlyContinue)
    $matches=@($processes | Where-Object { try { $_.Path -eq $exe } catch { $false } })
    try {
        if ($matches.Count -ne 1) { throw 'Exactly one already-running verified candidate is required. This tool does not launch the desktop app.' }
        $proc=$matches[0]
        $id=$proc.Id
        $started=$proc.StartTime
        $prevCpu=$proc.TotalProcessorTime.TotalSeconds
    } finally { foreach ($process in $processes) { $process.Dispose() } }
    $label=(Read-Host 'Workload: idle / tray / dashboard / containers / deskflip / shell / float / widgets / media / other').Trim().ToLowerInvariant()
    if ($label -notin @('idle','tray','dashboard','containers','deskflip','shell','float','widgets','media','other')) { $label='other' }
    $report.notes+='Use the same workload, display topology, power profile and comparable elapsed interval for both versions.'
    $clock=[Diagnostics.Stopwatch]::StartNew()
    $prevTime=$clock.Elapsed.TotalSeconds
    for ($i=0;$i -lt 12;$i++) {
        Start-Sleep -Seconds 5
        $proc=Get-Process -Id $id -ErrorAction Stop
        try {
            if ($proc.StartTime -ne $started -or $proc.Path -ne $exe) { throw 'Process identity changed.' }
            $now=$clock.Elapsed.TotalSeconds
            $cpu=$proc.TotalProcessorTime.TotalSeconds
            $corePercent=[Math]::Max(0,100*($cpu-$prevCpu)/[Math]::Max(0.001,$now-$prevTime))
            $gpu=$null; $gdi=$null; $user=$null
            try {
                $gpuRows=@(Get-CimInstance -ClassName Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -Filter ("Name LIKE 'pid_"+$id+"_%'") -OperationTimeoutSec 5)
                if ($gpuRows.Count -gt 0) { $gpu=($gpuRows | Measure-Object -Property UtilizationPercentage -Maximum).Maximum }
            } catch { }
            if ($guiAvailable) {
                try {
                    $g=[OpsisQa.GuiCounters]::GetGuiResources($proc.Handle,0)
                    $u=[OpsisQa.GuiCounters]::GetGuiResources($proc.Handle,1)
                    # Zero can also mean failure. Never label an unavailable counter zero.
                    if ($g -gt 0) { $gdi=$g }
                    if ($u -gt 0) { $user=$u }
                } catch { }
            }
            $report.samples+=@{workload=$label;elapsedSeconds=[Math]::Round($now,2);cpuPercentOneCore=[Math]::Round($corePercent,2);cpuPercentOfMachine=[Math]::Round($corePercent/[Environment]::ProcessorCount,2);workingSetMiB=[Math]::Round($proc.WorkingSet64/1MB,2);privateMiB=[Math]::Round($proc.PrivateMemorySize64/1MB,2);handles=$proc.HandleCount;gdiObjects=$gdi;userObjects=$user;gpuMaximumSingleEnginePercent=$gpu}
            $prevCpu=$cpu; $prevTime=$now
            Save-Report
        } finally { $proc.Dispose() }
    }
    if ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ne $report.binary.sha256) { throw 'Sample binary changed; resource data invalid for certification.' }
    $report.samplesValid=($report.samples.Count -eq 12)
    $report.notes+='Short observations of one process only. GPU maximum single-engine counter is not total GPU usage; null means unavailable. USER objects are not a count of all HWNDs.'
}
function Record-Observations {
    $exe=Select-Binary
    if (-not $exe) { Write-Host 'No verified binary. All observations will remain NOT_TESTED.' }
    Write-Host 'Only record tests actually performed with synthetic data. This tool does not perform manual actions.'
    Write-Host 'VM_ONLY and HOLD cases cannot be marked PASS here. See README-EL.md.'
    foreach ($case in $manifest.cases) {
        if ($case.PSObject.Properties['applicableVersions'] -and $TargetVersion -notin $case.applicableVersions) { continue }
        $state='NOT_TESTED'; $note=''
        if ($case.mode -eq 'PHYSICAL' -and $exe) {
            Write-Host ($case.id + ': ' + $case.description)
            do { $answer=(Read-Host 'P=observed pass, F=observed fail, S/Enter=not tested').Trim().ToUpperInvariant(); if (-not $answer){$answer='S'} } while ($answer -notin @('P','F','S'))
            if ($answer -ne 'S') {
                $note=(Read-Host 'Specific observation (no private text, filenames, account details)').Trim()
                if ($note) { $state=if($answer -eq 'P'){'PASS'}else{'FAIL'} }
            }
        }
        $report.observations+=@{id=$case.id;group=$case.group;mode=$case.mode;result=$state;note=$note;evidence='operator observation, not automatic certification'}
        Save-Report
    }
    if ($exe -and (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ne $report.binary.sha256) {
        $report.notes+='Candidate changed during observation; PASS entries invalid for certification.'
        foreach ($item in $report.observations) { if ($item.result -eq 'PASS') { $item.result='NOT_TESTED' } }
    }
}
try {
    Inventory
    if ($Mode -eq 'Menu') {
        Write-Host '1 Inventory only | 2 Headless selftest | 3 Resource sample (already-running candidate) | 4 Record manual observations'
        $choice=(Read-Host 'Choose 1-4 (Enter = inventory only)').Trim()
        $Mode=switch($choice){'2'{'SelfTest'} '3'{'Sample'} '4'{'Record'} default{'Inventory'}}
    }
    switch($Mode) {
        'SelfTest' { Self-Test }
        'Sample' { Sample-Resources }
        'Record' { Record-Observations }
    }
} catch {
    $report.notes+=('Stage failed: '+$_.Exception.GetType().Name)
    Write-Warning $_.Exception.Message
    throw
} finally {
    $report.completedUtc=[DateTime]::UtcNow.ToString('o')
    Save-Report
    $zip=Join-Path $run 'OPSIS-AMD-RESULTS.zip'
    Compress-Archive -LiteralPath (Join-Path $share 'amd-qa-report.json') -DestinationPath $zip
    Write-Host ('Send only this reviewed report ZIP: '+$zip)
    Write-Host 'No final certification. Missing, VM-only and held checks remain open.'
}

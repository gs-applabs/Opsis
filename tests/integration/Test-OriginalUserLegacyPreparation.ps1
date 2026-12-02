# Disposable Windows runner only. Exercise the published CLI with a distinct
# non-administrator account. Does not authorize replacement of installed files.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PublishDirectory,
    [Parameter(Mandatory)][string]$LegacyDirectory,
    [Parameter(Mandatory)][string]$PreviousSetup,
    [Parameter(Mandatory)][string]$EvidenceDirectory
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or !$env:RUNNER_TEMP -or
    [IO.Path]::GetFullPath($LegacyDirectory) -ne [IO.Path]::GetFullPath((Join-Path $env:RUNNER_TEMP 'Opsis-protected-2461'))) {
    throw 'Original-user fixture is restricted to the disposable legacy VM'
}
$id = [Guid]::NewGuid().ToString('N')
$name = 'OpsisVm' + $id.Substring(0,10)
$root = Join-Path $env:ProgramData ('Opsis-OriginalUser-' + $id)
$bin = Join-Path $root 'candidate'
$resultDir = Join-Path $root 'result'
$report = Join-Path $resultDir 'original-user.json'
$oldHash = (Get-FileHash -LiteralPath (Join-Path $LegacyDirectory 'Opsis.exe')).Hash
$user = $null
$sid = $null
$taskName = 'OpsisOriginalUser-' + $id
$taskRegistered = $false
try {
    $password = ConvertTo-SecureString ('Qz!9' + [Guid]::NewGuid().ToString('N') + 'aA') -AsPlainText -Force
    $user = New-LocalUser -Name $name -Password $password -Description 'Disposable OPSIS original-user CI fixture'
    $sid = $user.SID.Value
    # Let the Windows Task Scheduler perform a genuine password logon.
    # CreateProfile failed with RPC_X_BAD_STUB_DATA on both disposable VMs.
    # The child independently verifies the OS-managed profile and SID hive.
    $users = Get-LocalGroup -SID 'S-1-5-32-545'
    if (!(Get-LocalGroupMember -Group $users.Name | Where-Object { $_.SID.Value -eq $sid })) {
        Add-LocalGroupMember -Group $users.Name -Member $user
    }
    New-Item -ItemType Directory -Path $bin,$resultDir -Force | Out-Null
    Copy-Item -Path (Join-Path $PublishDirectory '*') -Destination $bin -Recurse -Force
    $setup = Join-Path $root 'previous-setup.exe'
    Copy-Item -LiteralPath $PreviousSetup -Destination $setup
    & icacls.exe $root /grant "*$($sid):(OI)(CI)(RX)" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Candidate read ACL failed' }
    & icacls.exe $resultDir /grant "*$($sid):(OI)(CI)(M)" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Fixture report ACL failed' }
    # The disposable old installation may be in a runner-private directory.
    & icacls.exe $LegacyDirectory /grant "*$($sid):(OI)(CI)(RX)" /T /Q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Legacy read ACL failed' }
    $child = Join-Path $root 'child.ps1'
    @'
param([string]$Exe,[string]$Legacy,[string]$Setup,[string]$Report,[string]$ExpectedSid)
$ErrorActionPreference='Stop'
$phase = 'launch'
try {
    [IO.File]::WriteAllText(($Report + '.started'),[DateTime]::UtcNow.ToString('O'))
    $phase = 'identity'
    $identity=[Security.Principal.WindowsIdentity]::GetCurrent()
    if ($identity.User.Value -ne $ExpectedSid -or
        ([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Wrong or elevated fixture identity'
    }
    Remove-Item Env:OPSIS_APPDATA -ErrorAction SilentlyContinue
    $phase = 'profile'
    $roaming=[Environment]::GetFolderPath([Environment+SpecialFolder]::ApplicationData,[Environment+SpecialFolderOption]::Create)
    $local=[Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData,[Environment+SpecialFolderOption]::Create)
    $profile=[Environment]::GetFolderPath([Environment+SpecialFolder]::UserProfile)
    if (!$roaming -or !$local -or !$profile -or
        !$roaming.StartsWith($profile.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or
        !$local.StartsWith($profile.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)) {
        throw 'Original profile and shell folders were not initialized'
    }
    $profileKey = 'Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\' + $ExpectedSid
    $registeredProfile = [Environment]::ExpandEnvironmentVariables((Get-ItemProperty -LiteralPath $profileKey -Name ProfileImagePath).ProfileImagePath)
    if (![string]::Equals([IO.Path]::GetFullPath($registeredProfile).TrimEnd('\'),[IO.Path]::GetFullPath($profile).TrimEnd('\'),[StringComparison]::OrdinalIgnoreCase) -or
        !(Test-Path -LiteralPath ('Registry::HKEY_USERS\' + $ExpectedSid))) {
        throw 'Original user does not have a matching registered and loaded Windows profile'
    }
    $phase = 'archive'
    $fixture=Join-Path $roaming 'Opsis'
    New-Item -ItemType Directory -Path $fixture -Force | Out-Null
    $sentinel=Join-Path $fixture 'original-user-fixture.txt'
    [IO.File]::WriteAllText($sentinel,'original-user-only')
    $before=(Get-FileHash -LiteralPath $sentinel).Hash
    $p=Start-Process -FilePath $Exe -WorkingDirectory (Split-Path -Parent $Exe) -ArgumentList ('--prepare-legacy-upgrade "'+$Legacy+'" "'+$Setup+'"') -PassThru
    if (!$p.WaitForExit(90000)) { Stop-Process -Id $p.Id -Force; throw 'Preparation CLI timeout' }
    if ($p.ExitCode -ne 0) { throw "Preparation CLI exit: $($p.ExitCode)" }
    $recovery=Join-Path $local 'OpsisUpgradeRecovery'
    $archives=@(Get-ChildItem -LiteralPath $recovery -Directory | Where-Object { $_.Name -notlike '*.pending' })
    if ($archives.Count -ne 1) { throw 'Expected one published archive in original-user profile' }
    $archive=$archives[0].FullName
    $manifest=Get-Content -LiteralPath (Join-Path $archive 'manifest.json') -Raw | ConvertFrom-Json
    $registry=Get-Content -LiteralPath (Join-Path $archive 'registry.json') -Raw | ConvertFrom-Json
    $copy=Join-Path $archive 'files\roaming-opsis\original-user-fixture.txt'
    if ($registry.UserSid -ne $ExpectedSid -or (Get-FileHash -LiteralPath $copy).Hash -ne $before -or
        (Get-FileHash -LiteralPath $sentinel).Hash -ne $before -or
        (Get-FileHash -LiteralPath (Join-Path $archive 'registry.json')).Hash -ne $manifest.RegistrySha256) {
        throw 'Original-user archive identity or bytes mismatch'
    }
    $archiveHash=(Get-FileHash -LiteralPath (Join-Path $archive 'manifest.json')).Hash
    function Invoke-Recheck([string]$digest,[bool]$expected) {
        $p=Start-Process -FilePath $Exe -WorkingDirectory (Split-Path -Parent $Exe) -ArgumentList ('--verify-legacy-preparation "'+$Legacy+'" "'+$Setup+'" "'+$archive+'" '+$digest) -PassThru
        if (!$p.WaitForExit(90000)) { Stop-Process -Id $p.Id -Force; throw 'Preparation recheck timeout' }
        if (($p.ExitCode -eq 0) -ne $expected) { throw "Unexpected recheck result: $($p.ExitCode)" }
    }
    $phase = 'recheck'
    Invoke-Recheck $archiveHash $true
    Invoke-Recheck ('0' * 64) $false
    try {
        [IO.File]::AppendAllText($sentinel,'changed-after-preparation')
        Invoke-Recheck $archiveHash $false
    } finally { [IO.File]::WriteAllText($sentinel,'original-user-only') }
    Invoke-Recheck $archiveHash $true
    @{passed=$true; sid=$ExpectedSid; entries=@($manifest.Entries).Count; archiveHash=$archiveHash; sourcePreserved=$true; recheck=$true; changedSourceRefused=$true; wrongDigestRefused=$true} |
        ConvertTo-Json | Set-Content -LiteralPath $Report -Encoding UTF8
    exit 0
} catch {
    @{passed=$false;phase=$phase;error=$_.Exception.Message} | ConvertTo-Json | Set-Content -LiteralPath $Report -Encoding UTF8
    exit 1
}
'@ | Set-Content -LiteralPath $child -Encoding UTF8
    $cred = [pscredential]::new("$env:COMPUTERNAME\$name",$password)
    $args = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + $child +
        '" -Exe "' + (Join-Path $bin 'Opsis.exe') + '" -Legacy "' + $LegacyDirectory +
        '" -Setup "' + $setup + '" -Report "' + $report + '" -ExpectedSid "' + $sid + '"'
    $action = New-ScheduledTaskAction -Execute "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Argument $args -WorkingDirectory $root
    $settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Minutes 9) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    # No trigger, highest privileges, stored script secret, or persistent task.
    # The disposable password is supplied only to Task Scheduler and not printed.
    Register-ScheduledTask -TaskName $taskName -Action $action -Settings $settings -User $cred.UserName -Password ($cred.GetNetworkCredential().Password) -RunLevel Limited -ErrorAction Stop | Out-Null
    $taskRegistered = $true
    $previousRun = (Get-ScheduledTaskInfo -TaskName $taskName).LastRunTime
    Start-ScheduledTask -TaskName $taskName
    $startedAt = [DateTime]::UtcNow
    $deadline = $startedAt.AddMinutes(8)
    $nextDiagnostic = $startedAt
    do {
        Start-Sleep -Seconds 2
        $task = Get-ScheduledTask -TaskName $taskName
        $info = Get-ScheduledTaskInfo -TaskName $taskName
        $now = [DateTime]::UtcNow
        $hasStarted = Test-Path -LiteralPath ($report + '.started')
        $hasReport = Test-Path -LiteralPath $report
        $terminal = $task.State -notin @('Running','Queued')
        $finished = $terminal -and ($hasReport -or $info.LastRunTime -gt $previousRun)
        if ($now -ge $nextDiagnostic) {
            Write-Host ("Original-user task: state={0} lastResult={1} lastRun={2:o} started={3} report={4}" -f $task.State,$info.LastTaskResult,$info.LastRunTime,$hasStarted,$hasReport)
            $nextDiagnostic = $now.AddSeconds(15)
        }
        if (!$hasStarted -and $now -ge $startedAt.AddSeconds(90)) { break }
    } until ($finished -or $now -ge $deadline)
    if (!$finished -or !(Test-Path -LiteralPath $report)) {
        # Only report events for this unique disposable task, never dump the log or credentials.
        try {
            Get-WinEvent -FilterHashtable @{LogName='Microsoft-Windows-TaskScheduler/Operational';StartTime=$startedAt.ToLocalTime()} -MaxEvents 300 -ErrorAction Stop |
                Where-Object { $_.Message -and $_.Message.Contains($taskName) } |
                Select-Object -First 12 | ForEach-Object { Write-Host ("Task event {0}: {1}" -f $_.Id,$_.Message) }
        } catch { Write-Host ("Task event log unavailable: " + $_.Exception.Message) }
        throw ("Standard-user task did not produce evidence: state={0}, result={1}, started={2}" -f $task.State,$info.LastTaskResult,$hasStarted)
    }
    if (!(Test-Path -LiteralPath $report)) { throw "No standard-user evidence, task result $($info.LastTaskResult)" }
    $result=Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
    if ($info.LastTaskResult -ne 0 -or !$result.passed -or $result.sid -ne $sid -or
        (Get-FileHash -LiteralPath (Join-Path $LegacyDirectory 'Opsis.exe')).Hash -ne $oldHash) {
        throw "Original-user preparation failed at $($result.phase): $($result.error)"
    }
    Copy-Item -LiteralPath $report -Destination (Join-Path $EvidenceDirectory 'original-user-preparation.json')
    Write-Host 'PASS actual non-administrator original-user preparation CLI and preserved installed executable'
} finally {
    if ($taskRegistered) {
        Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
        Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
    }
    if ($sid) {
        & icacls.exe $LegacyDirectory /remove:g "*$sid" /T /Q | Out-Null
        if ($LASTEXITCODE -ne 0) { Write-Warning 'Disposable legacy ACL cleanup failed' }
    }
    if ($sid) {
        Get-CimInstance Win32_UserProfile -Filter "SID='$sid'" -ErrorAction SilentlyContinue |
            Where-Object { !$_.Loaded -and !$_.Special } | Remove-CimInstance -ErrorAction SilentlyContinue
    }
    if ($user) { Remove-LocalUser -SID $user.SID -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue }
}

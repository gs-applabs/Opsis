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
try {
    $password = ConvertTo-SecureString ('Qz!9' + [Guid]::NewGuid().ToString('N') + 'aA') -AsPlainText -Force
    $user = New-LocalUser -Name $name -Password $password -Description 'Disposable OPSIS original-user CI fixture'
    $sid = $user.SID.Value
    # The original-user process must have a genuine OS profile, not a synthetic
    # AppData override. The child independently verifies SID and loaded hive.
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
    $phase = 'clean-install-data-restore'
    function Invoke-Restore([string]$digest,[bool]$expected) {
        $p=Start-Process -FilePath $Exe -WorkingDirectory (Split-Path -Parent $Exe) -ArgumentList ('--restore-legacy-data "'+$archive+'" '+$digest) -PassThru
        if (!$p.WaitForExit(90000)) { Stop-Process -Id $p.Id -Force; throw 'Data restore CLI timeout' }
        if (($p.ExitCode -eq 0) -ne $expected) { throw "Unexpected restore result: $($p.ExitCode)" }
    }
    Invoke-Restore ('0' * 64) $false
    try {
        [IO.File]::AppendAllText($sentinel,'external-change')
        $conflictHash=(Get-FileHash -LiteralPath $sentinel).Hash
        Invoke-Restore $archiveHash $false
        if ((Get-FileHash -LiteralPath $sentinel).Hash -ne $conflictHash) { throw 'Restore overwrote conflicting data' }
    } finally { [IO.File]::WriteAllText($sentinel,'original-user-only') }
    Remove-Item -LiteralPath $sentinel
    Invoke-Restore $archiveHash $true
    if ((Get-FileHash -LiteralPath $sentinel).Hash -ne $before) { throw 'Missing original-user data not restored' }
    Invoke-Restore $archiveHash $true
    @{passed=$true; sid=$ExpectedSid; entries=@($manifest.Entries).Count; archiveHash=$archiveHash; sourcePreserved=$true; recheck=$true; changedSourceRefused=$true; wrongDigestRefused=$true; missingDataRestored=$true; conflictingDataPreserved=$true; restoreRetry=$true} |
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
    # Explicit Win32 logon/profile lifetime. Unlike the failed scheduler launch,
    # this returns actual Win32 errors and waits on the real child process handle.
    Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Diagnostics;
public static class OpsisVmOriginalLogon {
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct PROFILEINFO {
        public int Size, Flags;
        public string UserName, ProfilePath, DefaultPath, ServerName, PolicyPath;
        public IntPtr Profile;
    }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct STARTUPINFO {
        public int cb;
        public string reserved, desktop, title;
        public int x,y,xSize,ySize,xChars,yChars,fill,flags;
        public short show, reserved2;
        public IntPtr reservedPtr, stdin, stdout, stderr;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_INFORMATION {
        public IntPtr process, thread;
        public int processId, threadId;
    }
    [DllImport("advapi32.dll", EntryPoint="LogonUserW", CharSet=CharSet.Unicode, SetLastError=true, ExactSpelling=true)]
    static extern bool LogonUser(string user,string domain,string password,int type,int provider,out IntPtr token);
    [DllImport("userenv.dll", EntryPoint="LoadUserProfileW", CharSet=CharSet.Unicode, SetLastError=true, ExactSpelling=true)]
    static extern bool LoadUserProfile(IntPtr token, ref PROFILEINFO info);
    [DllImport("userenv.dll", SetLastError=true)]
    static extern bool UnloadUserProfile(IntPtr token, IntPtr profile);
    [DllImport("userenv.dll", SetLastError=true)]
    static extern bool CreateEnvironmentBlock(out IntPtr env, IntPtr token, bool inherit);
    [DllImport("userenv.dll")]
    static extern bool DestroyEnvironmentBlock(IntPtr env);
    [DllImport("advapi32.dll", EntryPoint="CreateProcessWithLogonW", CharSet=CharSet.Unicode, SetLastError=true, ExactSpelling=true)]
    static extern bool CreateProcessWithLogon(string user,string domain,string password,int logonFlags,
        string application,StringBuilder command,int flags,IntPtr env,string cwd,ref STARTUPINFO startup,out PROCESS_INFORMATION process);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern uint WaitForSingleObject(IntPtr handle,uint milliseconds);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GetExitCodeProcess(IntPtr process,out uint code);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
    static Exception Error(string phase) {
        int code=Marshal.GetLastWin32Error();
        return new Win32Exception(code,phase+" failed, Win32 "+code);
    }
    public static int Run(string user,string domain,string password,string exe,string args,string cwd) {
        IntPtr token=IntPtr.Zero, env=IntPtr.Zero;
        var profile=new PROFILEINFO {Size=Marshal.SizeOf(typeof(PROFILEINFO)), Flags=1, UserName=user};
        var process=new PROCESS_INFORMATION();
        bool loaded=false;
        try {
            if (!LogonUser(user,domain,password,2,0,out token)) throw Error("LogonUserW");
            if (!LoadUserProfile(token,ref profile)) throw Error("LoadUserProfileW");
            loaded=true;
            if (profile.Profile==IntPtr.Zero) throw new InvalidOperationException("No loaded profile handle");
            if (!CreateEnvironmentBlock(out env,token,false)) throw Error("CreateEnvironmentBlock");
            var startup=new STARTUPINFO {cb=Marshal.SizeOf(typeof(STARTUPINFO))};
            var command=new StringBuilder("\""+exe+"\" "+args);
            // The profile is already held loaded explicitly; use that user's environment.
            if (!CreateProcessWithLogon(user,domain,password,0,exe,command,0x400,env,cwd,ref startup,out process))
                throw Error("CreateProcessWithLogonW");
            Console.WriteLine("Original-user actual child PID "+process.processId);
            uint wait=WaitForSingleObject(process.process,480000);
            if (wait!=0) {
                try { using (var p=Process.GetProcessById(process.processId)) { if (!p.HasExited) { p.Kill(true); p.WaitForExit(10000); } } } catch (Exception ex) { Console.WriteLine("Child cleanup: "+ex.Message); }
                if (wait==258) throw new TimeoutException("Original-user actual child timed out");
                throw Error("WaitForSingleObject");
            }
            uint code;
            if (!GetExitCodeProcess(process.process,out code)) throw Error("GetExitCodeProcess");
            return unchecked((int)code);
        } finally {
            if (process.thread!=IntPtr.Zero) CloseHandle(process.thread);
            if (process.process!=IntPtr.Zero) CloseHandle(process.process);
            if (env!=IntPtr.Zero) DestroyEnvironmentBlock(env);
            if (loaded && !UnloadUserProfile(token,profile.Profile)) Console.WriteLine("UnloadUserProfile failed: Win32 "+Marshal.GetLastWin32Error());
            if (token!=IntPtr.Zero) CloseHandle(token);
        }
    }
}
'@
    $exitCode = [OpsisVmOriginalLogon]::Run($name,$env:COMPUTERNAME,$cred.GetNetworkCredential().Password,
        "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe",$args,$root)
    if (!(Test-Path -LiteralPath $report)) {
        throw "No standard-user evidence, child exit $exitCode, started=$(Test-Path -LiteralPath ($report+'.started'))"
    }
    $result=Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
    if ($exitCode -ne 0 -or !$result.passed -or $result.sid -ne $sid -or
        (Get-FileHash -LiteralPath (Join-Path $LegacyDirectory 'Opsis.exe')).Hash -ne $oldHash) {
        throw "Original-user preparation failed at $($result.phase): $($result.error)"
    }
    Copy-Item -LiteralPath $report -Destination (Join-Path $EvidenceDirectory 'original-user-preparation.json')
    Write-Host 'PASS actual non-administrator original-user preparation CLI and preserved installed executable'
} finally {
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

param(
    [Parameter(Mandatory=$true)][ValidateSet('v1.9.1','v1.9.2','v1.9.10','v2.1.3','v2.4.6.1')][string]$Tag,
    [Parameter(Mandatory=$true)][string]$Output
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Disposable hosted Windows VM only' }
$hashes = @{
    'v1.9.1' = '17d760f005fca8a52554e04bd573264ffda3dcb2d902e97fd46f33ce1a040d5d'
    'v1.9.2' = '1eec3090af326e96f2102c5c4fa1562cc0131b616d134bf89b2e439306834c49'
    'v1.9.10' = 'd6b2c4ebeadbc30aedf1b956bc1cfd1dceaf39d0021fdb67b92756e4e302b346'
    'v2.1.3' = 'f456ea8c7a41070a7277b036ad5754a46e1485b342b4035cf092ca5cf2aef19b'
    'v2.4.6.1' = '44149c1ce99e85732c5425aa28c40b79565d9607e2e5b7b26414917564602599'
}
$out = New-Item -ItemType Directory -Force $Output
$base = Join-Path $env:RUNNER_TEMP ("OPSIS-historic-splash-" + $Tag)
New-Item -ItemType Directory -Force $base | Out-Null
$setup = Join-Path $base 'OpsisSetup.exe'
$install = Join-Path $base 'installed'
$asset = if ($Tag -in @('v1.9.1','v1.9.2')) { 'MotionDeskStudioSetup.exe' } else { 'OpsisSetup.exe' }
$url = "https://github.com/gs-applabs/Opsis/releases/download/$Tag/$asset"
Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $setup
$actual = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actual -ne $hashes[$Tag]) { throw "Historical installer hash mismatch: $Tag" }
$env:OPSIS_APPDATA = Join-Path $base 'isolated-profile'
New-Item -ItemType Directory -Force $env:OPSIS_APPDATA | Out-Null
$env:OPSIS_E2E = '1'
$installArgs = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LANG=english /DIR="' + $install + '" /LOG="' + (Join-Path $out.FullName 'setup.log') + '"'
$setupProcess = Start-Process -FilePath $setup -ArgumentList $installArgs -PassThru
if (!$setupProcess.WaitForExit(300000)) { Stop-Process -Id $setupProcess.Id -Force; throw 'Historical setup timeout' }
if ($setupProcess.ExitCode -ne 0) { throw "Historical setup failed: $($setupProcess.ExitCode)" }
$candidates = @(Get-ChildItem -LiteralPath $install -File -Filter '*.exe' | Where-Object { $_.Name -in @('Opsis.exe','MotionDeskStudio.exe','MotionDesk.exe') })
if ($candidates.Count -ne 1) { throw 'Historical executable identity ambiguous' }
$exe = $candidates[0].FullName
$name = [IO.Path]::GetFileNameWithoutExtension($exe)
$session = (Get-Process -Id $PID).SessionId
function OwnedProcesses {
    @(Get-Process -Name $name -ErrorAction SilentlyContinue | Where-Object {
        $_.SessionId -eq $session -and $_.Path -eq $exe
    })
}
# Any automatic launch from this isolated historical installer is stopped.
# No other executable or process is selected by this test.
$previous = @(OwnedProcesses)
foreach ($p in $previous) {
    if (!$p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue; if (!$p.WaitForExit(10000)) { throw 'Historical auto-launch did not exit' } }
}
& dotnet --list-runtimes | Set-Content -Encoding UTF8 (Join-Path $out.FullName 'dotnet-runtimes.txt')
Write-Host "Verified installed executable $exe, version $($candidates[0].VersionInfo.FileVersion), session $session"
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class OpsisHistoricalWindows {
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left,Top,Right,Bottom; }
    public sealed class Item {
        public long Handle; public int ProcessId; public string Title,ClassName;
        public int X,Y,Width,Height; public bool Foreground;
    }
    private delegate bool EnumProc(IntPtr hwnd,IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc fn,IntPtr data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd,out Rect r);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd,StringBuilder b,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd,StringBuilder b,int n);
    public static Item[] Read(int[] pids) {
        var set=new HashSet<int>(pids); var items=new List<Item>(); var foreground=GetForegroundWindow();
        EnumWindows(delegate(IntPtr h,IntPtr unused) {
            uint p; GetWindowThreadProcessId(h,out p); if(!set.Contains((int)p)||!IsWindowVisible(h))return true;
            Rect r;if(!GetWindowRect(h,out r)||r.Right-r.Left<60||r.Bottom-r.Top<40)return true;
            var t=new StringBuilder(512);var c=new StringBuilder(256);GetWindowText(h,t,t.Capacity);GetClassName(h,c,c.Capacity);
            items.Add(new Item{Handle=h.ToInt64(),ProcessId=(int)p,Title=t.ToString(),ClassName=c.ToString(),
                X=r.Left,Y=r.Top,Width=r.Right-r.Left,Height=r.Bottom-r.Top,Foreground=h==foreground});return true;
        },IntPtr.Zero);return items.ToArray();
    }
}
'@
$observed = New-Object 'System.Collections.Generic.List[object]'
$seen = @{}
$screen = [System.Windows.Forms.SystemInformation]::VirtualScreen
$clock = [Diagnostics.Stopwatch]::StartNew()
$launch = Start-Process -FilePath $exe -WorkingDirectory $install -PassThru `
    -RedirectStandardOutput (Join-Path $out.FullName 'stdout.txt') -RedirectStandardError (Join-Path $out.FullName 'stderr.txt')
$processSeen = @{}
try {
    while ($clock.Elapsed.TotalSeconds -lt 18) {
        $running = @(OwnedProcesses)
        foreach ($process in $running) {
            if (!$processSeen.ContainsKey($process.Id)) {
                $processSeen[$process.Id] = $clock.ElapsedMilliseconds
                Write-Host "Observed historical process PID $($process.Id) at $($clock.ElapsedMilliseconds) ms"
            }
        }
        $pids = [int[]]@($running | ForEach-Object { $_.Id })
        foreach($w in [OpsisHistoricalWindows]::Read($pids)) {
            $key = "$($w.ProcessId):$($w.Handle):$($w.Width):$($w.Height):$($w.Title)"
            if ($seen.ContainsKey($key)) { continue }
            $seen[$key] = $true
            $image = $null
            # The captured region belongs to the verified process; no full-desktop screenshots.
            if ($observed.Count -lt 16 -and $w.X -ge $screen.Left -and $w.Y -ge $screen.Top -and
                ($w.X+$w.Width) -le $screen.Right -and ($w.Y+$w.Height) -le $screen.Bottom -and $w.Width -le 4000 -and $w.Height -le 3000) {
                try {
                    $bitmap = [System.Drawing.Bitmap]::new([int]$w.Width,[int]$w.Height)
                    try {
                        $graphics = [Drawing.Graphics]::FromImage($bitmap)
                        try { $graphics.CopyFromScreen($w.X,$w.Y,0,0,$bitmap.Size) } finally { $graphics.Dispose() }
                        $image = "window-$($observed.Count).png"
                        $bitmap.Save((Join-Path $out.FullName $image),[Drawing.Imaging.ImageFormat]::Png)
                    } finally { $bitmap.Dispose() }
                } catch { Write-Warning "Window-region capture failed: $($_.Exception.Message)"; $image=$null }
            }
            $observed.Add([ordered]@{elapsedMs=$clock.ElapsedMilliseconds;pid=$w.ProcessId;hwnd=$w.Handle;title=$w.Title;className=$w.ClassName;width=$w.Width;height=$w.Height;foreground=$w.Foreground;regionCapture=$image})
            Write-Host "Observed window $($w.Width)x$($w.Height), class=$($w.ClassName), title=$($w.Title)"
        }
        Start-Sleep -Milliseconds 30
    }
    # Windows PowerShell 5.1 can throw "Argument types do not match" for
    # @($genericList). Convert explicitly; retain evidence even if no HWND.
    $launch.Refresh()
    $exitCode = if ($launch.HasExited) { $launch.ExitCode } else { $null }
    $windowArray = $observed.ToArray()
    [ordered]@{tag=$Tag;installerSha256=$actual;executable=$candidates[0].Name;fileVersion=$candidates[0].VersionInfo.FileVersion;observationMs=$clock.ElapsedMilliseconds;launchPid=$launch.Id;launchExited=$launch.HasExited;launchExitCode=$exitCode;observedProcessCount=$processSeen.Count;windows=$windowArray;limitation='Polling and window-region captures cannot exclude shorter-lived or obscured windows; no automatic claim of original splash absence.'} | ConvertTo-Json -Depth 6 | Set-Content -Encoding UTF8 (Join-Path $out.FullName 'observation.json')
    Write-Host "Historical observation: launchExited=$($launch.HasExited), exitCode=$exitCode, observedProcessCount=$($processSeen.Count), windows=$($observed.Count)"
    if ($observed.Count -eq 0) { throw 'No visible historical window captured; evidence inconclusive' }
    Write-Host "Observed $($observed.Count) distinct window identities/sizes/titles for $Tag"
} finally {
    OwnedProcesses | Stop-Process -Force -ErrorAction SilentlyContinue
}

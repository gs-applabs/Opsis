param(
  [ValidateSet('baseline-first','candidate-first')][string]$Order='baseline-first',
  [ValidateRange(1,30)][int]$Cycles=6,
  [ValidateRange(2,120)][int]$SoakMinutes=8,
  [ValidateSet('3600-historical','3750-stability','3800-r5-p114')][string]$Baseline='3600-historical'
)
$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Disposable hosted Windows VM only' }
$root=(Get-Location).Path
$out=Join-Path $root 'evidence/paired'
New-Item -ItemType Directory -Force $out | Out-Null
$baselineSha=switch ($Baseline) {
  '3800-r5-p114' { '0c6b0a9869eb346d345d1592fa4598418c2ebbdb' }
  '3750-stability' { '837060b3cadba4663f6c83dd85798ad23bcd24df' }
  '3600-historical' { '32892aa8909511c78320e044b257a59f21d37d02' }
}
$baselineVersion=switch ($Baseline) {
  '3800-r5-p114' { '3.6.0.3800' }
  '3750-stability' { '3.6.0.3750' }
  '3600-historical' { '3.0.0.3600' }
}
$candidate=(git rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $candidate -notmatch '^[a-f0-9]{40}$') { throw 'Candidate identity unavailable' }
if ($candidate -ne $env:GITHUB_SHA) { throw 'Candidate checkout mismatch' }
$work=Join-Path $env:RUNNER_TEMP 'opsis-paired-resource-source'
git fetch --depth=1 origin $baselineSha
if ($LASTEXITCODE -ne 0) { throw 'Exact baseline fetch failed' }
git worktree add --detach $work $baselineSha
if ($LASTEXITCODE -ne 0) { throw 'Exact baseline worktree failed' }
$harnessPaths=@('src/Services/UiAudit.cs','src/Services/UiResourceAudit.cs')
# The newer harness is partial; include the additional owner in the strict
# byte-identity check whenever it exists in either tree.
if ((Test-Path (Join-Path $root 'src/Services/UiAudit.Buttons.cs')) -or
    (Test-Path (Join-Path $work 'src/Services/UiAudit.Buttons.cs'))) {
  $harnessPaths+='src/Services/UiAudit.Buttons.cs'
}
$harnessIdentity=@()
foreach ($path in $harnessPaths) {
  if (!(Test-Path (Join-Path $work $path)) -or !(Test-Path (Join-Path $root $path))) {
    throw "Non-identical audit harness presence: $path"
  }
  $old=(git -C $work hash-object $path).Trim()
  $new=(git hash-object $path).Trim()
  if ($old -ne $new) { throw "Non-identical audit harness: $path" }
  $harnessIdentity+=@{path=$path;gitBlob=$new}
}
$cases=@{
  baseline=@{source=$work;sha=$baselineSha;version=$baselineVersion}
  candidate=@{source=$root;sha=$candidate;version=([xml](Get-Content -LiteralPath (Join-Path $root 'Version.props') -Raw)).Project.PropertyGroup.OpsisAppVersion}
}
$pages='Dashboard,Wallpaper,Widgets,Performance'
$env:OPSIS_E2E='1'
$env:OPSIS_AUDIT_RESOURCE_CYCLES=[string]$Cycles
$env:OPSIS_AUDIT_SOAK_MINUTES=[string]$SoakMinutes
$env:OPSIS_AUDIT_PAGES=$pages
$env:OPSIS_AUDIT_NOCLICK='1'
$env:OPSIS_AUDIT_BUTTONS='0'
$env:OPSIS_AUDIT_THEME='Dark'
$env:OPSIS_AUDIT_SKIN='Studio'
$env:OPSIS_AUDIT_LANGUAGE='en'
$env:OPSIS_AUDIT_WIDTH='1100'
[ordered]@{order=$Order;runner=$env:RUNNER_OS;image=$env:ImageOS;imageVersion=$env:ImageVersion;logicalProcessors=[Environment]::ProcessorCount;baseline=$baselineSha;baselineSelection=$Baseline;candidate=$candidate;harness=$harnessIdentity;pages=$pages;cycles=$Cycles;soakMinutes=$SoakMinutes;scope='existing UiResourceAudit host plus tracked WebView2, not complete process tree'} | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $out 'protocol.json')
# External read-only diagnostics: count only HWNDs owned by the exact process.
# USER objects also include non-HWND resources, so these counts cannot explain all USER objects.
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
public static class OpsisWindowInventory {
    private delegate bool EnumProc(IntPtr h, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc fn, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr h, EnumProc fn, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint tid, EnumProc fn, IntPtr data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr h,StringBuilder name,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr process,uint flags);
    public sealed class Item { public string Kind, ClassName; public bool Visible; }
    public static Item[] Read(int pid) {
        var seen=new HashSet<IntPtr>(); var result=new List<Item>();
        Action<IntPtr,string> add=delegate(IntPtr h,string kind) {
            uint owner; GetWindowThreadProcessId(h,out owner);
            if(owner!=(uint)pid || !seen.Add(h))return;
            var name=new StringBuilder(256); GetClassName(h,name,name.Capacity);
            result.Add(new Item{Kind=kind,ClassName=name.ToString(),Visible=IsWindowVisible(h)});
        };
        EnumWindows(delegate(IntPtr h,IntPtr d) {
            uint owner; GetWindowThreadProcessId(h,out owner);
            if(owner==(uint)pid) {
                add(h,"top");
                EnumChildWindows(h,delegate(IntPtr c,IntPtr unused){add(c,"child");return true;},IntPtr.Zero);
            }
            return true;
        },IntPtr.Zero);
        using(var p=Process.GetProcessById(pid)) {
            foreach(ProcessThread t in p.Threads) using(t) {
                EnumThreadWindows((uint)t.Id,delegate(IntPtr h,IntPtr d){add(h,"thread");return true;},IntPtr.Zero);
            }
        }
        IntPtr msg=new IntPtr(-3),prev=IntPtr.Zero;
        for(int i=0;i<4096;i++) {
            IntPtr h=FindWindowEx(msg,prev,null,null); if(h==IntPtr.Zero)break;
            add(h,"message"); prev=h;
        }
        return result.ToArray();
    }
}
'@
# Build both binaries before measuring either one.
foreach ($name in @('baseline','candidate')) {
  $case=$cases[$name]
  $bin=Join-Path $env:RUNNER_TEMP "opsis-resource-$name-bin"
  $case.bin=$bin
  Push-Location $case.source
  try {
    dotnet publish Opsis.csproj -c Release -r win-x64 --self-contained false -o $bin
    if ($LASTEXITCODE -ne 0) { throw "Publish failed: $name" }
    $exe=Get-Item (Join-Path $bin 'Opsis.exe')
    if ($exe.VersionInfo.FileVersion -ne $case.version) { throw "Wrong version: $name" }
    $case.hash=(Get-FileHash $exe.FullName -Algorithm SHA256).Hash
  } finally { Pop-Location }
}
$sequence=if ($Order -eq 'baseline-first') { @('baseline','candidate') } else { @('candidate','baseline') }
foreach ($name in $sequence) {
  $case=$cases[$name]
  $dest=New-Item -ItemType Directory -Force (Join-Path $out $name)
  $env:OPSIS_APPDATA=Join-Path $env:RUNNER_TEMP "opsis-resource-$name-profile"
  if (Test-Path $env:OPSIS_APPDATA) { throw 'Profile must be fresh' }
  New-Item -ItemType Directory $env:OPSIS_APPDATA | Out-Null
  $exe=Join-Path $case.bin 'Opsis.exe'
  $clock=[Diagnostics.Stopwatch]::StartNew()
  $p=Start-Process -FilePath $exe -WorkingDirectory $case.bin -ArgumentList @('--ui-audit',('"' + $dest.FullName + '"')) -PassThru
  $inventory=New-Object 'System.Collections.Generic.List[object]'
  $deadlineMs=($SoakMinutes*60+300+$Cycles*40)*1000
  while (!$p.WaitForExit(5000) -and $clock.ElapsedMilliseconds -lt $deadlineMs) {
    try {
      $p.Refresh()
      if ($p.HasExited) { break }
      $windows=[OpsisWindowInventory]::Read($p.Id)
      $groups=@($windows | Group-Object Kind,ClassName,Visible | ForEach-Object {
        [ordered]@{kind=$_.Group[0].Kind;className=$_.Group[0].ClassName;visible=$_.Group[0].Visible;count=$_.Count}
      })
      $inventory.Add([ordered]@{elapsedMs=$clock.ElapsedMilliseconds;user=[OpsisWindowInventory]::GetGuiResources($p.Handle,1);
        gdi=[OpsisWindowInventory]::GetGuiResources($p.Handle,0);handles=$p.HandleCount;
        privateBytes=$p.PrivateMemorySize64;windowCount=$windows.Length;classes=$groups})
    } catch { Write-Host "Window inventory sample unavailable: $($_.Exception.GetType().Name)" }
  }
  $p.Refresh()
  $timedOut=!$p.HasExited
  if ($timedOut) { Stop-Process -Id $p.Id -Force; if(!$p.WaitForExit(10000)){throw 'Audit process did not terminate'} }
  [ordered]@{scope='read-only exact-host HWND class counts; no titles, no other processes; USER includes other objects';samples=$inventory.ToArray()} |
    ConvertTo-Json -Depth 7 | Set-Content -Encoding UTF8 (Join-Path $dest.FullName 'window-inventory.json')
  [ordered]@{sha=$case.sha;version=$case.version;exeSha256=$case.hash;elapsedMs=$clock.ElapsedMilliseconds;exitCode=$p.ExitCode;timedOut=$timedOut} | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $dest.FullName 'execution.json')
  Write-Host "Measured $name, exit=$($p.ExitCode), timeout=$timedOut"
  if (Test-Path (Join-Path $dest.FullName 'ui-resources.json')) {
    $data=Get-Content (Join-Path $dest.FullName 'ui-resources.json') -Raw | ConvertFrom-Json
    Write-Host ("OPSIS_PAIRED_"+$name.ToUpperInvariant()+" "+($data.trend | ConvertTo-Json -Depth 7 -Compress))
  }
  # Separate per-build profiles; allow tracked browser child processes to retire.
  Start-Sleep -Seconds 10
}

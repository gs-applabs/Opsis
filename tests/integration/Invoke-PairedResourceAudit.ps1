param([ValidateSet('baseline-first','candidate-first')][string]$Order='baseline-first')
$ErrorActionPreference='Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Disposable hosted Windows VM only' }
$root=(Get-Location).Path
$out=Join-Path $root 'evidence/paired'
New-Item -ItemType Directory -Force $out | Out-Null
$baseline='32892aa8909511c78320e044b257a59f21d37d02'
$candidate=(git rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0 -or $candidate -notmatch '^[a-f0-9]{40}$') { throw 'Candidate identity unavailable' }
if ($candidate -ne $env:GITHUB_SHA) { throw 'Candidate checkout mismatch' }
$work=Join-Path $env:RUNNER_TEMP 'opsis-3600-resource-source'
git fetch --depth=1 origin $baseline
if ($LASTEXITCODE -ne 0) { throw 'Exact baseline fetch failed' }
git worktree add --detach $work $baseline
if ($LASTEXITCODE -ne 0) { throw 'Exact baseline worktree failed' }
foreach ($path in @('src/Services/UiAudit.cs','src/Services/UiResourceAudit.cs')) {
  $old=(git -C $work hash-object $path).Trim()
  $new=(git hash-object $path).Trim()
  if ($old -ne $new) { throw "Non-identical audit harness: $path" }
}
$cases=@{
  baseline=@{source=$work;sha=$baseline;version='3.0.0.3600'}
  candidate=@{source=$root;sha=$candidate;version='3.6.0.3750'}
}
$pages='Dashboard,Wallpaper,Widgets,Performance'
$env:OPSIS_E2E='1'
$env:OPSIS_AUDIT_RESOURCE_CYCLES='3'
$env:OPSIS_AUDIT_SOAK_MINUTES='2'
$env:OPSIS_AUDIT_PAGES=$pages
$env:OPSIS_AUDIT_NOCLICK='1'
$env:OPSIS_AUDIT_THEME='Dark'
$env:OPSIS_AUDIT_SKIN='Studio'
$env:OPSIS_AUDIT_LANGUAGE='en'
$env:OPSIS_AUDIT_WIDTH='1100'
[ordered]@{order=$Order;runner=$env:RUNNER_OS;image=$env:ImageOS;imageVersion=$env:ImageVersion;logicalProcessors=[Environment]::ProcessorCount;baseline=$baseline;candidate=$candidate;pages=$pages;cycles=3;soakMinutes=2;scope='existing UiResourceAudit host plus tracked WebView2, not complete process tree'} | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $out 'protocol.json')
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
  $timedOut=!$p.WaitForExit(900000)
  if ($timedOut) { Stop-Process -Id $p.Id -Force; $p.WaitForExit() }
  [ordered]@{sha=$case.sha;version=$case.version;exeSha256=$case.hash;elapsedMs=$clock.ElapsedMilliseconds;exitCode=$p.ExitCode;timedOut=$timedOut} | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $dest.FullName 'execution.json')
  Write-Host "Measured $name, exit=$($p.ExitCode), timeout=$timedOut"
  if (Test-Path (Join-Path $dest.FullName 'ui-resources.json')) {
    $data=Get-Content (Join-Path $dest.FullName 'ui-resources.json') -Raw | ConvertFrom-Json
    Write-Host ("OPSIS_PAIRED_"+$name.ToUpperInvariant()+" "+($data.trend | ConvertTo-Json -Depth 7 -Compress))
  }
  # Separate per-build profiles; allow tracked browser child processes to retire.
  Start-Sleep -Seconds 10
}

$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Disposable GitHub-hosted Windows runner required'
}
$root = Join-Path $env:RUNNER_TEMP ('opsis-live-media-' + [guid]::NewGuid().ToString('N'))
$profile = Join-Path $root 'electron-profile'
$ap = Join-Path $root 'host-profile'
$results = Join-Path (Resolve-Path 'compat-results').Path 'live-four-app'
$marker = 'OPSIS-SMTC-' + [guid]::NewGuid().ToString('N')
$wave = Join-Path $root ($marker + '.wav')
New-Item -ItemType Directory -Force $profile,$ap,$results | Out-Null
$media = $null
$hostProcess = $null
try {
    $stream = [IO.File]::Create($wave)
    $writer = New-Object IO.BinaryWriter($stream)
    try {
        $rate = 8000; $samples = $rate * 120; $bytes = $samples * 2
        $writer.Write([Text.Encoding]::ASCII.GetBytes('RIFF'))
        $writer.Write([int]($bytes + 36))
        $writer.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt '))
        $writer.Write([int]16); $writer.Write([int16]1); $writer.Write([int16]1)
        $writer.Write([int]$rate); $writer.Write([int]($rate * 2))
        $writer.Write([int16]2); $writer.Write([int16]16)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('data')); $writer.Write([int]$bytes)
        # Very quiet generated tone; no user files or external media.
        $period = New-Object byte[] 160
        for ($i=0; $i -lt 80; $i++) {
            $sample = [int16](100 * [Math]::Sin(2 * [Math]::PI * 440 * $i / $rate))
            [Array]::Copy([BitConverter]::GetBytes($sample),0,$period,$i*2,2)
        }
        for ($i=0; $i -lt ($samples / 80); $i++) { $writer.Write($period) }
    } finally { $writer.Dispose(); $stream.Dispose() }
    $env:WAVEFRAME_USER_DATA = $profile
    $env:WAVEFRAME_NO_SPLASH = '1'
    $env:OPSIS_E2E = '1'
    $env:OPSIS_APPDATA = $ap
    $env:OPSIS_E2E_MEDIA_MARKER = $marker
    $c = Join-Path $ap 'plugins/Crawler'; $h = Join-Path $ap 'plugins/Chronikologio'
    New-Item -ItemType Directory -Force $c,$h | Out-Null
    Copy-Item plugin-crawler/* $c -Force -Recurse
    Copy-Item plugin-chronikologio/* $h -Force -Recurse
    $mediaDir = (Resolve-Path '_compat/media-suite').Path
    # Use the same package CLI as the proven electron.cmd selftest shim.
    # Absolute CLI path avoids shell-dependent require() output and cwd lookup.
    $packageDir = Join-Path $mediaDir 'node_modules/electron'
    $declared = Get-Content -LiteralPath (Join-Path $mediaDir 'package.json') -Raw | ConvertFrom-Json
    $installed = Get-Content -LiteralPath (Join-Path $packageDir 'package.json') -Raw | ConvertFrom-Json
    if ($installed.version -ne $declared.devDependencies.electron) { throw 'Installed Electron version differs from pinned package' }
    $cli = Join-Path $packageDir 'cli.js'
    if (!(Test-Path -LiteralPath $cli -PathType Leaf)) { throw 'Electron package CLI missing' }
    $node = (Get-Command node.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
    if (!(Test-Path -LiteralPath $node -PathType Leaf)) { throw 'Node executable missing' }
    Write-Host "Launching pinned Electron $($installed.version) via its package CLI"
    $stdout = Join-Path $results 'electron-stdout.log'
    $stderr = Join-Path $results 'electron-stderr.log'
    # Disposable runner only; a loopback debugging port allows the test to
    # observe the real renderer and exercise its existing Play button.
    $listener = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback,0)
    $listener.Start()
    try { $port = $listener.LocalEndpoint.Port } finally { $listener.Stop() }
    $media = Start-Process -FilePath $node -WorkingDirectory $mediaDir -ArgumentList ('"' + $cli + '" --remote-debugging-address=127.0.0.1 --remote-debugging-port=' + $port + ' . "' + $wave + '"') -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
    Start-Sleep -Milliseconds 750
    if ($media.HasExited) {
        if (Test-Path -LiteralPath $stderr) { Get-Content -LiteralPath $stderr -Tail 30 | Write-Host }
        throw "Electron CLI exited before host startup: $($media.ExitCode)"
    }
    # Distinguish a missing/blocked media renderer from a missing OS session.
    # Do not publish a fake session or bypass the actual audio engine.
    Get-Service Audiosrv,AudioEndpointBuilder -ErrorAction SilentlyContinue |
        Select-Object Name,Status | ConvertTo-Json | Set-Content (Join-Path $results 'audio-services.json')
    & $node (Join-Path $PSScriptRoot 'Observe-LiveMediaRenderer.cjs') $mediaDir $wave $port (Join-Path $results 'renderer-playback.json')
    if ($LASTEXITCODE -ne 0) { throw 'Real Media Suite renderer did not prove playback; inspect renderer-playback.json' }
    $hostProcess = Start-Process (Resolve-Path 'publish/Opsis.exe').Path -ArgumentList '--test-plugin-widget',('"' + $results + '"') -PassThru
    if (!$hostProcess.WaitForExit(150000)) { throw 'Live four-app host timed out' }
    if ($hostProcess.ExitCode -ne 0) {
        if (Test-Path (Join-Path $results 'live-media-session.json')) { Get-Content (Join-Path $results 'live-media-session.json') -Raw }
        Write-Host "Electron CLI exited=$($media.HasExited)"
        foreach ($log in @($stdout,$stderr)) {
            if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 30 | Write-Host }
        }
        throw "Live four-app host failed: $($hostProcess.ExitCode)"
    }
    $summary = Get-Content (Join-Path $results 'plugin-widget.txt') -Raw
    $live = Get-Content (Join-Path $results 'live-media-session.json') -Raw | ConvertFrom-Json
    if (!$live.passed -or $live.marker -ne $marker -or
        $summary -notmatch 'replaced=True' -or $summary -notmatch 'chronikologio' -or
        $summary -notmatch 'giorstergiopoulos.opsisnewscrawler' -or $summary -notmatch 'san-simera') {
        throw 'Live four-app evidence incomplete'
    }
    [ordered]@{
        schema=1; passed=$true; host=(git rev-parse HEAD).Trim()
        media=(git -C _compat/media-suite rev-parse HEAD).Trim()
        crawler=(git -C _compat/crawler rev-parse HEAD).Trim()
        chronikologio=(git -C _compat/chronikologio rev-parse HEAD).Trim()
        source=$live.source; scope=$live.scope
    } | ConvertTo-Json | Set-Content (Join-Path $results 'four-app-source-evidence.json')
    Write-Host "PASS live four-app media source=$($live.source)"
} finally {
    foreach ($process in @($hostProcess,$media)) {
        if ($null -ne $process) {
            try {
                if (!$process.HasExited) {
                    [void]$process.CloseMainWindow()
                    if (!$process.WaitForExit(5000)) {
                        # Only the exact spawned process tree in the disposable VM.
                        & taskkill.exe /PID $process.Id /T /F | Out-Null
                        [void]$process.WaitForExit(5000)
                    }
                }
            } finally { $process.Dispose() }
        }
    }
    Remove-Item Env:OPSIS_E2E_MEDIA_MARKER,Env:WAVEFRAME_USER_DATA,Env:WAVEFRAME_NO_SPLASH,Env:OPSIS_APPDATA,Env:OPSIS_E2E -ErrorAction SilentlyContinue
    Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue
}

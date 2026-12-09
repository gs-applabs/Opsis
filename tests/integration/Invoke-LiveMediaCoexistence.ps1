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
    # Resolve the installed binary using Electron's own package entry point,
    # not an assumed internal dist path. Node resolves relative to the actual checkout.
    Push-Location $mediaDir
    try {
        $resolvedElectron = & node -p "require('electron')"
        if ($LASTEXITCODE -ne 0 -or @($resolvedElectron).Count -ne 1) { throw 'Electron module did not resolve exactly one executable' }
        $electron = [IO.Path]::GetFullPath([string]$resolvedElectron)
    } finally { Pop-Location }
    $packageRoot = [IO.Path]::GetFullPath((Join-Path $mediaDir 'node_modules')).TrimEnd('\') + '\'
    if (!$electron.StartsWith($packageRoot,[StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($electron) -ne 'electron.exe' -or
        !(Test-Path -LiteralPath $electron -PathType Leaf)) {
        throw "Resolved Electron binary is not present inside the pinned package: $electron"
    }
    Write-Host "Resolved pinned Electron: $electron"
    $stdout = Join-Path $results 'electron-stdout.log'
    $stderr = Join-Path $results 'electron-stderr.log'
    $media = Start-Process -FilePath $electron -WorkingDirectory $mediaDir -ArgumentList ('"' + $mediaDir + '" "' + $wave + '"') -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
    Start-Sleep -Milliseconds 750
    if ($media.HasExited) { throw "Electron exited before host startup: $($media.ExitCode)" }
    $hostProcess = Start-Process (Resolve-Path 'publish/Opsis.exe').Path -ArgumentList '--test-plugin-widget',('"' + $results + '"') -PassThru
    if (!$hostProcess.WaitForExit(150000)) { throw 'Live four-app host timed out' }
    if ($hostProcess.ExitCode -ne 0) {
        if (Test-Path (Join-Path $results 'live-media-session.json')) { Get-Content (Join-Path $results 'live-media-session.json') -Raw }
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
                    if (!$process.WaitForExit(5000)) { Stop-Process -Id $process.Id -Force }
                }
            } finally { $process.Dispose() }
        }
    }
    Remove-Item Env:OPSIS_E2E_MEDIA_MARKER,Env:WAVEFRAME_USER_DATA,Env:WAVEFRAME_NO_SPLASH,Env:OPSIS_APPDATA,Env:OPSIS_E2E -ErrorAction SilentlyContinue
    Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue
}

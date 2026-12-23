# Build-time recovery from the durable, pinned historical release. Never runs the old installer.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination,[switch]$IncludeFogValley,[switch]$IncludeApprovedAdditions,[switch]$CuratedReviewOnly,[switch]$HistoricalDeltaReviewOnly,[string]$HistoricalStaging)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Destination) { throw 'Recovery destination already exists; use a new directory' }
$Destination = [IO.Path]::GetFullPath($Destination)
$work = Join-Path ([IO.Path]::GetTempPath()) ('opsis-seasonal-r5-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    gh release download wallpapers-addon-v1.4.6 --repo gs-applabs/Opsis --pattern 'OpsisWallpapersAddOnSetup-1.4.6.exe' --dir $work
    if ($LASTEXITCODE -ne 0) { throw 'Historical release download failed' }
    $installer = Join-Path $work 'OpsisWallpapersAddOnSetup-1.4.6.exe'
    if ((Get-Item $installer).Length -ne 742602498 -or (Get-FileHash $installer -Algorithm SHA256).Hash -ne 'ffac590e866bec0bb73db1a0b4ca55b183983a3e1ce59f023e596d067647cec8') { throw 'Historical installer hash or length mismatch' }
    $zip = Join-Path $work 'innounp-2.zip'
    Invoke-WebRequest -UseBasicParsing -Uri 'https://github.com/jrathlev/InnoUnpacker-Windows-GUI/releases/download/ui_2_2_14/innounp-2.zip' -OutFile $zip
    if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne '078ddb005aa17e669f0b5545980bff92200f7401418174172dca0d75f9e5d8f0') { throw 'Unpacker digest mismatch' }
    Expand-Archive -LiteralPath $zip -DestinationPath (Join-Path $work 'unpacker')
    $tools = @(Get-ChildItem (Join-Path $work 'unpacker') -Recurse -File -Filter 'innounp*.exe')
    if ($tools.Count -ne 1) { throw 'Unexpected unpacker archive layout' }
    $extract = Join-Path $work 'extracted'
    New-Item -ItemType Directory -Path $extract | Out-Null
    & $tools[0].FullName '-x' '-y' "-d$extract" $installer
    if ($LASTEXITCODE -ne 0) { throw 'Read-only extraction failed; never execute the installer' }
    $packs = @(Get-ChildItem $extract -Recurse -Directory -Filter 'opsis-100' | Where-Object { Test-Path (Join-Path $_.FullName 'opsis-review-reconstructed-autumn-spectrum/wallpaper.webm') })
    if ($packs.Count -ne 1) { throw 'Historical pack root missing or ambiguous' }
    if ($HistoricalDeltaReviewOnly) {
        if ($IncludeFogValley -or $IncludeApprovedAdditions -or $CuratedReviewOnly -or !(Test-Path -LiteralPath $HistoricalStaging -PathType Leaf)) { throw 'Historical delta review must be isolated and have its pinned staging report' }
        python (Join-Path $PSScriptRoot 'recover_historical_delta.py') --root $packs[0].FullName --staging $HistoricalStaging --output $Destination
        if ($LASTEXITCODE -ne 0) { throw 'Historical delta inventory or recovery failed' }
        return
    }
    if ($CuratedReviewOnly) {
        if ($IncludeFogValley -or $IncludeApprovedAdditions) { throw 'Review recovery is separate from installer media' }
        python (Join-Path $PSScriptRoot 'recover-curated-review.py') --root $packs[0].FullName --output $Destination
        if ($LASTEXITCODE -ne 0) { throw 'Curated historical review recovery failed' }
        return
    }
    $repo = Split-Path (Split-Path $PSScriptRoot)
    $ledger = Join-Path $repo 'docs/history/r41-merge-03/maintenance-3620-3645/docs/OPSIS-APPROVED-SEASONAL-R5.json'
    python (Join-Path $PSScriptRoot 'verify-seasonal-r5.py') --root $packs[0].FullName --ledger $ledger --report (Join-Path $work 'audit.json') --copy-to $Destination
    if ($LASTEXITCODE -ne 0) { throw 'Approved Seasonal R5 extraction or decoding failed' }
    if ($IncludeFogValley) {
        $weatherLedger = Join-Path $repo 'addons/opsis-100/authoring/weather-2026-12-08/approved-videos.json'
        python (Join-Path $PSScriptRoot 'weather_video_recovery.py') --root $packs[0].FullName --ledger $weatherLedger --report (Join-Path $Destination 'weather-recovery-audit.json') --copy-to $Destination --require-id 'opsis-100-066'
        if ($LASTEXITCODE -ne 0) { throw 'Required exact Fog Valley recovery failed' }
    }
    if ($IncludeApprovedAdditions) {
        python (Join-Path $PSScriptRoot 'approved_video_additions.py') --root $packs[0].FullName --destination $Destination --ledger (Join-Path $PSScriptRoot 'approved-core-additions.json')
        if ($LASTEXITCODE -ne 0) { throw 'Approved additions recovery or decode failed' }
    }
    Write-Host "Verified approved built-in video sources at $Destination"
}
finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }

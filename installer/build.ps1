[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Compiler,
    [string] $CrawlerSetup,
    [string] $BuiltInVideoSource,
    [string] $CrawlerSha256 = '4718cb73af484d9728e9dfe63a2d240fa1745858cad998c85fdcf660d3cf71e3'
)
$ErrorActionPreference = 'Stop'
$compilerPath = (Resolve-Path -LiteralPath $Compiler).Path
$repo = Split-Path $PSScriptRoot
$destination = Join-Path $repo 'publish'
$dotnetProject = Join-Path $repo 'Opsis.csproj'
$installer = Join-Path $repo 'installer.iss'
$arguments = @("/DPublishDir=$destination")
if ($CrawlerSetup) {
    $crawlerPath = (Resolve-Path -LiteralPath $CrawlerSetup).Path
    $hash = (Get-FileHash -LiteralPath $crawlerPath -Algorithm SHA256).Hash
    if ($hash -ne $CrawlerSha256) { throw 'The Crawler setup does not match the selected release SHA-256.' }
    $arguments += "/DCrawlerSetup=$crawlerPath"
}

# Self-contained: Opsis ships its own .NET 11, so a Windows .NET update can never remove files from under the running app.
dotnet publish $dotnetProject --configuration Release --runtime win-x64 --self-contained true -o $destination
if ($LASTEXITCODE -ne 0) { throw 'Opsis publish failed.' }
# dotnet publish may leave stale outputs in a reused directory. Refuse to
# package any old external Containers engine, rather than silently ship it.
$legacyContainers = @(Get-ChildItem -LiteralPath $destination -Recurse -File -Filter 'OpsisContainers.*')
if ($legacyContainers.Count -gt 0) { throw 'Legacy OpsisContainers runtime artifact found in publish output. Use a clean publish directory.' }
# The complete user-facing installer owns its video payload; no add-on download at install time.
$temporarySource = !$BuiltInVideoSource
if ($temporarySource) { $BuiltInVideoSource = Join-Path ([IO.Path]::GetTempPath()) ('opsis-built-in-' + [Guid]::NewGuid().ToString('N')) }
try {
    if ($temporarySource) { & (Join-Path $repo 'tools/wallpaper/Get-ApprovedSeasonalR5.ps1') -Destination $BuiltInVideoSource -IncludeFogValley -IncludeApprovedAdditions }
    python (Join-Path $repo 'tools/wallpaper/stage-core-videos.py') --source $BuiltInVideoSource --publish $destination --ledger (Join-Path $repo 'docs/history/r41-merge-03/maintenance-3620-3645/docs/OPSIS-APPROVED-SEASONAL-R5.json') --weather-ledger (Join-Path $repo 'addons/opsis-100/authoring/weather-2026-12-08/approved-videos.json') --additions-ledger (Join-Path $repo 'tools/wallpaper/approved-core-additions.json')
    if ($LASTEXITCODE -ne 0) { throw 'Required built-in video payload failed verification.' }
} finally {
    if ($temporarySource -and (Test-Path -LiteralPath $BuiltInVideoSource)) { Remove-Item -LiteralPath $BuiltInVideoSource -Recurse -Force }
}
$arguments += '/DRequireCoreVideoPack'
# Verify the approved intro (with audio) was included in the publish output.
$introFile = Join-Path $destination 'assets/intro/intro.mp4'
if (-not (Test-Path -LiteralPath $introFile -PathType Leaf)) { throw 'Approved OPSIS intro is missing from publish.' }
if ((Get-FileHash -LiteralPath $introFile -Algorithm SHA256).Hash -ne '35a74f4e3752d8f899742c9ca7f6e726770a3d09953492f10ac9eb125f69e539') { throw 'Published OPSIS intro SHA-256 mismatch.' }
& (Join-Path $repo 'tools/emit-release-identity.ps1') -PublishDir $destination -OutFile (Join-Path $repo 'Output/release-identity.json')
& (Join-Path $PSScriptRoot 'explorer/Build-Explorer.ps1') -OutputDirectory $destination -AllowClassicMenu
& $compilerPath @arguments $installer
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }

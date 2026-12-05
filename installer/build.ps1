[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Compiler,
    [string] $CrawlerSetup,
    [string] $CrawlerSha256 = 'ead8bffa467aeb3545c9a4f7c758f5173e842eb12b9480dea8321cce16c55aa0'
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

dotnet publish $dotnetProject --configuration Release --runtime win-x64 --self-contained false -o $destination
if ($LASTEXITCODE -ne 0) { throw 'Opsis publish failed.' }
# dotnet publish may leave stale outputs in a reused directory. Refuse to
# package any old external Containers engine, rather than silently ship it.
$legacyContainers = @(Get-ChildItem -LiteralPath $destination -Recurse -File -Filter 'OpsisContainers.*')
if ($legacyContainers.Count -gt 0) { throw 'Legacy OpsisContainers runtime artifact found in publish output. Use a clean publish directory.' }
# Verify the approved intro (with audio) was included in the publish output.
$introFile = Join-Path $destination 'assets/intro/intro.webm'
if (-not (Test-Path -LiteralPath $introFile -PathType Leaf)) { throw 'Approved OPSIS intro is missing from publish.' }
if ((Get-FileHash -LiteralPath $introFile -Algorithm SHA256).Hash -ne '085ea37f65ddbd865fbb33a88ce810eb0047d417a62397e719625ae4789317e3') { throw 'Published OPSIS intro SHA-256 mismatch.' }
& (Join-Path $repo 'tools/emit-release-identity.ps1') -PublishDir $destination -OutFile (Join-Path $repo 'Output/release-identity.json')
& (Join-Path $PSScriptRoot 'explorer/Build-Explorer.ps1') -OutputDirectory $destination -AllowClassicMenu
& $compilerPath @arguments $installer
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }

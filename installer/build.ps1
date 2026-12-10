[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Compiler,
    [string] $CrawlerSetup,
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
    if ($CrawlerSha256 -notmatch '^[a-fA-F0-9]{64}
}

dotnet publish $dotnetProject --configuration Release --runtime win-x64 --self-contained false -o $destination
if ($LASTEXITCODE -ne 0) { throw 'Opsis publish failed.' }
# dotnet publish may leave stale outputs in a reused directory. Refuse to
# package any old external Containers engine, rather than silently ship it.
$legacyContainers = @(Get-ChildItem -LiteralPath $destination -Recurse -File -Filter 'OpsisContainers.*')
if ($legacyContainers.Count -gt 0) { throw 'Legacy OpsisContainers runtime artifact found in publish output. Use a clean publish directory.' }
# Verify the approved intro (with audio) was included in the publish output.
$introFile = Join-Path $destination 'assets/intro/intro.mp4'
if (-not (Test-Path -LiteralPath $introFile -PathType Leaf)) { throw 'Approved OPSIS intro is missing from publish.' }
if ((Get-FileHash -LiteralPath $introFile -Algorithm SHA256).Hash -ne '35a74f4e3752d8f899742c9ca7f6e726770a3d09953492f10ac9eb125f69e539') { throw 'Published OPSIS intro SHA-256 mismatch.' }
& (Join-Path $repo 'tools/emit-release-identity.ps1') -PublishDir $destination -OutFile (Join-Path $repo 'Output/release-identity.json')
& (Join-Path $PSScriptRoot 'explorer/Build-Explorer.ps1') -OutputDirectory $destination -AllowClassicMenu
& $compilerPath @arguments $installer
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }
 -or $hash -ne $CrawlerSha256) { throw 'The Crawler setup does not match the selected release SHA-256.' }
    $arguments += "/DCrawlerSetup=$crawlerPath"
    $arguments += "/DCrawlerEmbeddedSha256=$CrawlerSha256"
}

dotnet publish $dotnetProject --configuration Release --runtime win-x64 --self-contained false -o $destination
if ($LASTEXITCODE -ne 0) { throw 'Opsis publish failed.' }
# dotnet publish may leave stale outputs in a reused directory. Refuse to
# package any old external Containers engine, rather than silently ship it.
$legacyContainers = @(Get-ChildItem -LiteralPath $destination -Recurse -File -Filter 'OpsisContainers.*')
if ($legacyContainers.Count -gt 0) { throw 'Legacy OpsisContainers runtime artifact found in publish output. Use a clean publish directory.' }
# Verify the approved intro (with audio) was included in the publish output.
$introFile = Join-Path $destination 'assets/intro/intro.mp4'
if (-not (Test-Path -LiteralPath $introFile -PathType Leaf)) { throw 'Approved OPSIS intro is missing from publish.' }
if ((Get-FileHash -LiteralPath $introFile -Algorithm SHA256).Hash -ne '35a74f4e3752d8f899742c9ca7f6e726770a3d09953492f10ac9eb125f69e539') { throw 'Published OPSIS intro SHA-256 mismatch.' }
& (Join-Path $repo 'tools/emit-release-identity.ps1') -PublishDir $destination -OutFile (Join-Path $repo 'Output/release-identity.json')
& (Join-Path $PSScriptRoot 'explorer/Build-Explorer.ps1') -OutputDirectory $destination -AllowClassicMenu
& $compilerPath @arguments $installer
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }

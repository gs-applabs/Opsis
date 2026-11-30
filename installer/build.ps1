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
& (Join-Path $repo 'tools/emit-release-identity.ps1') -PublishDir $destination -OutFile (Join-Path $repo 'Output/release-identity.json')
& (Join-Path $PSScriptRoot 'explorer/Build-Explorer.ps1') -OutputDirectory $destination -AllowClassicMenu
& $compilerPath @arguments $installer
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }

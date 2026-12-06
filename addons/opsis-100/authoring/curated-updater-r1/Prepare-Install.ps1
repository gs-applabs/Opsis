param([string]$Target,[switch]$DryRun)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root=$PSScriptRoot
$media=Join-Path $root 'media'
$manifest=Get-Content -LiteralPath (Join-Path $root 'manifest.json') -Raw | ConvertFrom-Json
$id='opsis-spectrum-inox-rails'
$dest=Join-Path $media $id
function Hash([string]$p){(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}
try{
    if(!(Test-Path -LiteralPath $dest -PathType Container)){
        $source=Join-Path $root 'OPSIS-Inox-Rails-V4-original-recovered.zip'
        if(!(Test-Path -LiteralPath $source -PathType Leaf)){throw 'Place OPSIS-Inox-Rails-V4-original-recovered.zip beside Install.cmd (do not extract it).'}
        if((Hash $source) -cne '7c559d8ea1b857966d13fdfe0973012e86390670e83a811984858148d7bf02e9'){throw 'Inox archive checksum mismatch.'}
        $tmp=Join-Path $media ('.verified-inox-'+[Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $tmp | Out-Null
        try{
            $z=[IO.Compression.ZipFile]::OpenRead($source)
            try{
                foreach($p in $manifest.files.PSObject.Properties){
                    if(!$p.Name.StartsWith("$id/")){continue}
                    $n=$p.Name.Substring($id.Length+1)
                    if($n -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]*$'){throw 'Unsafe member name.'}
                    $matches=@($z.Entries|Where-Object{$_.FullName -ceq $n})
                    if($matches.Count -ne 1){throw "Missing or duplicate member: $n"}
                    $f=Join-Path $tmp $n
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($matches[0],$f,$false)
                    if((Hash $f) -cne [string]$p.Value){throw "Inox checksum mismatch: $n"}
                }
            }finally{$z.Dispose()}
            [IO.Directory]::Move($tmp,$dest)
        }finally{
            if(Test-Path -LiteralPath $tmp){Remove-Item -LiteralPath $tmp -Recurse -Force}
        }
    }
    $arguments=@('-NoProfile','-ExecutionPolicy','Bypass','-File',(Join-Path $root 'Install-Wallpapers.ps1'))
    if($Target){$arguments+=@('-Target',$Target)}
    if($DryRun){$arguments+='-DryRun'}
    & (Join-Path $PSHOME 'powershell.exe') @arguments
    exit $LASTEXITCODE
}catch{Write-Host $_.Exception.Message -ForegroundColor Red;exit 1}

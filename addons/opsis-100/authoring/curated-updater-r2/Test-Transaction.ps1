param()
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2
$src=$PSScriptRoot
$work=Join-Path $env:RUNNER_TEMP ('opsis-curated-fixture-'+[Guid]::NewGuid().ToString('N'))
$hostDir=Join-Path $work 'host'
$pack=Join-Path $hostDir 'wallpapers\packs\opsis-100'
$pkg=Join-Path $work 'package'
$key='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{6B53AD88-5B18-4EC3-9A2F-B2AB14408E05}_is1'
function Digest([string]$p){(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}
function Put([string]$p,[string]$v){New-Item -ItemType Directory -Path (Split-Path -Parent $p) -Force|Out-Null;[IO.File]::WriteAllText($p,$v)}
function MakeTheme([string]$p,[string]$id,[string]$value){
    Put (Join-Path $p 'opsis-wallpaper.json') ('{"WallpaperId":"'+$id+'"}')
    Put (Join-Path $p 'wallpaper.webm') $value
}
function FileMap([string]$dir){
    $h=[ordered]@{}
    foreach($f in Get-ChildItem -LiteralPath $dir -File){$h[$f.Name]=Digest $f.FullName}
    $h
}
function Require([bool]$ok,[string]$message){if(!$ok){throw $message}}
function RunUpdate([int]$expected,[bool]$dry){
    $args=@('-NoProfile','-ExecutionPolicy','Bypass','-File',(Join-Path $pkg 'Install-Wallpapers.ps1'),'-Target',$hostDir)
    if($dry){$args+='-DryRun'}
    & (Join-Path $PSHOME 'powershell.exe') @args
    Require ($LASTEXITCODE -eq $expected) "Unexpected updater exit $LASTEXITCODE, expected $expected"
}
if(Test-Path -LiteralPath $key){throw 'Fixture refuses to alter an existing real installer registration.'}
try{
    New-Item -ItemType Directory -Path $pack,$pkg -Force|Out-Null
    Copy-Item -LiteralPath (Join-Path $src 'Install-Wallpapers.ps1') -Destination $pkg
    Put (Join-Path $hostDir 'Opsis.exe') 'TEST MARKER ONLY; never launched'
    New-Item -Path $key -Force|Out-Null
    New-ItemProperty -LiteralPath $key -Name DisplayVersion -Value '1.4.5' -PropertyType String|Out-Null
    New-ItemProperty -LiteralPath $key -Name InstallLocation -Value $hostDir -PropertyType String|Out-Null
    $prototypes=@()
    foreach($i in 1..100){
        $id='opsis-100-{0:D3}' -f $i
        $folder='fixture-{0:D3}' -f $i
        $p=Join-Path $pack $folder
        MakeTheme $p $id ("synthetic old prototype "+$i)
        $prototypes+=@{id=$id;folder=$folder;files=(FileMap $p)}
    }
    $cid='opsis-christmas-spectrum'
    $christmas=Join-Path $pack $cid
    MakeTheme $christmas $cid 'old synthetic Christmas'
    Put (Join-Path $christmas 'poster.webp') 'old poster'
    Put (Join-Path $christmas 'index.html') 'unchanged player'
    $static=Join-Path $pack 'static-christmas-custom'
    $unknown=Join-Path $pack 'owner-custom'
    MakeTheme $unknown 'owner-custom' 'preserve owner custom'
    $unknownHash=Digest (Join-Path $unknown 'wallpaper.webm')
    $media=Join-Path $pkg 'media'
    Put (Join-Path $media "$cid\wallpaper.webm") 'new synthetic Christmas'
    Put (Join-Path $media "$cid\poster.webp") 'new poster'
    $ids=@('opsis-spectrum-inox-rails','opsis-volos-lantern-spectrum','opsis-cinematic-mechanical-time')
    foreach($id in $ids){MakeTheme (Join-Path $media $id) $id "synthetic media $id"}
    $files=[ordered]@{}
    foreach($d in Get-ChildItem -LiteralPath $media -Directory){
        foreach($f in Get-ChildItem -LiteralPath $d.FullName -File){$files[($d.Name+'/'+$f.Name)]=Digest $f.FullName}
    }
    $old=FileMap $christmas
    $legacyDir=Join-Path $work 'legacy-inox'
    Put (Join-Path $legacyDir 'opsis-wallpaper.json') '{"WallpaperId":"opsis-spectrum-inox-rails"}'
    Put (Join-Path $legacyDir 'wallpaper.mp4') 'synthetic original MP4 master'
    Put (Join-Path $legacyDir 'poster.png') 'old original PNG'
    $legacyInox=FileMap $legacyDir
    @{status='REVIEW_ONLY';baselineVersion='1.4.5';prototypeFolders=$prototypes;baselineChristmas=$old;files=$files;addIds=$ids;legacyInox=$legacyInox}|ConvertTo-Json -Depth 10|Set-Content -LiteralPath (Join-Path $pkg 'manifest.json') -Encoding UTF8
    # Dry run must work when separate static Christmas does not exist.
    RunUpdate 0 $true
    Require ((Get-ChildItem -LiteralPath $pack -Directory).Count -eq 102) 'Dry run modified installed folders'
    # Tampered prototype must block the full transaction before any move.
    $bad=Join-Path $pack 'fixture-001\wallpaper.webm'
    Put $bad 'tampered'
    RunUpdate 1 $false
    Require ((Get-ChildItem -LiteralPath $pack -Directory).Count -eq 102) 'Failed preflight modified folders'
    Require ((Digest (Join-Path $christmas 'wallpaper.webm')) -eq $old['wallpaper.webm']) 'Failed preflight replaced Christmas'
    Put $bad 'synthetic old prototype 1'
    # Static Christmas at an arbitrary folder remains unchanged.
    MakeTheme $static 'opsis-christmas-static' 'static Christmas keep'
    $staticHash=Digest (Join-Path $static 'wallpaper.webm')
    RunUpdate 0 $false
    Require ((Get-ChildItem -LiteralPath $pack -Directory).Count -eq 6) 'Expected six retained/added themes'
    Require ((Digest (Join-Path $static 'wallpaper.webm')) -eq $staticHash) 'Static Christmas was modified'
    Require ((Digest (Join-Path $unknown 'wallpaper.webm')) -eq $unknownHash) 'Custom wallpaper was modified'
    Require ((Digest (Join-Path $christmas 'wallpaper.webm')) -eq $files["$cid/wallpaper.webm"]) 'Christmas not replaced'
    $backup=@(Get-ChildItem -LiteralPath (Join-Path $hostDir 'wallpaper-addon-backups') -Directory)
    Require ($backup.Count -eq 1) 'Expected one backup transaction'
    Require ((Get-ChildItem -LiteralPath (Join-Path $backup[0].FullName 'originals') -Directory).Count -eq 101) 'Originals not preserved'
    foreach($p in $prototypes){
        foreach($f in $p.files.Keys){
            Require ((Digest (Join-Path (Join-Path (Join-Path $backup[0].FullName 'originals') $p.folder) $f)) -eq $p.files[$f]) 'Archived prototype hash mismatch'
        }
    }
    RunUpdate 0 $false
    Require (@(Get-ChildItem -LiteralPath (Join-Path $hostDir 'wallpaper-addon-backups') -Directory).Count -eq 1) 'Rerun created another backup'
    # Exercise exact legacy MP4 -> WebM migration, with refusal of modified legacy bytes.
    $inox=Join-Path $pack 'opsis-spectrum-inox-rails'
    [IO.Directory]::Move($inox,(Join-Path $work 'previous-webm'))
    Copy-Item -LiteralPath $legacyDir -Destination $inox -Recurse
    Put (Join-Path $inox 'wallpaper.mp4') 'modified MP4'
    RunUpdate 1 $false
    Require (Test-Path -LiteralPath (Join-Path $inox 'wallpaper.mp4')) 'Modified legacy folder lost'
    Put (Join-Path $inox 'wallpaper.mp4') 'synthetic original MP4 master'
    RunUpdate 0 $true
    Require (Test-Path -LiteralPath (Join-Path $inox 'wallpaper.mp4')) 'Dry run moved MP4'
    RunUpdate 0 $false
    Require (!(Test-Path -LiteralPath (Join-Path $inox 'wallpaper.mp4'))) 'Legacy MP4 remained active'
    Require ((Digest (Join-Path $inox 'wallpaper.webm')) -eq $files['opsis-spectrum-inox-rails/wallpaper.webm']) 'VP9 fixture not installed'
    $backups=@(Get-ChildItem -LiteralPath (Join-Path $hostDir 'wallpaper-addon-backups') -Directory)
    Require ($backups.Count -eq 2) 'Expected legacy migration backup'
    $saved=@($backups | Where-Object {Test-Path -LiteralPath (Join-Path $_.FullName 'originals/opsis-spectrum-inox-rails/wallpaper.mp4')})
    Require ($saved.Count -eq 1) 'Original MP4 backup absent'
    Require ((Digest (Join-Path $saved[0].FullName 'originals/opsis-spectrum-inox-rails/wallpaper.mp4')) -eq $legacyInox['wallpaper.mp4']) 'Original MP4 backup hash mismatch'
    RunUpdate 0 $false
    Require (@(Get-ChildItem -LiteralPath (Join-Path $hostDir 'wallpaper-addon-backups') -Directory).Count -eq 2) 'Second rerun created another backup'
    Write-Host 'PASS: exact legacy MP4 migration, modified media refusal, preserved master, idempotent VP9 overlay.'
    Write-Host 'PASS: static absent dry run; modified prototype refusal; 100 archived; static/custom preserved; Christmas replaced; three added; idempotent. SYNTHETIC FILE FIXTURE, NOT HOST PLAYBACK.'
}finally{
    if(Test-Path -LiteralPath $key){Remove-Item -LiteralPath $key -Recurse -Force}
    if(Test-Path -LiteralPath $work){Remove-Item -LiteralPath $work -Recurse -Force}
}

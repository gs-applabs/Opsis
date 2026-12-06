param([string]$Target, [switch]$DryRun)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2
$root=$PSScriptRoot
$media=Join-Path $root 'media'
$m=Get-Content -LiteralPath (Join-Path $root 'manifest.json') -Raw | ConvertFrom-Json
function NoLink([string]$p) {
    if(Test-Path -LiteralPath $p) {
        if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Linked path refused: $p"}
    }
}
function Hash([string]$p) {
    NoLink $p
    if(!(Test-Path -LiteralPath $p -PathType Leaf)){throw "Missing file: $p"}
    (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Check([string]$p,[string]$h) {
    if((Hash $p) -cne $h){throw "SHA256 mismatch: $p"}
}
function SafeName([string]$n) {
    if($n -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]*$' -or $n -match '\.\.$'){throw "Unsafe name: $n"}
}
function Walk([string]$p) {
    NoLink $p
    foreach($x in Get-ChildItem -LiteralPath $p -Force){
        NoLink $x.FullName
        if($x.PSIsContainer){Walk $x.FullName}else{$x}
    }
}
function ExactTree([string]$p,$expected) {
    if(!(Test-Path -LiteralPath $p -PathType Container)){throw "Missing folder: $p"}
    $actual=@(Walk $p)
    $keys=@($expected.PSObject.Properties)
    if($actual.Count -ne $keys.Count){throw "Unknown or missing files in $p; nothing will be overwritten."}
    foreach($e in $keys){
        $n=[string]$e.Name
        foreach($part in $n.Split('/')){SafeName $part}
        Check (Join-Path $p ($n.Replace('/','\'))) ([string]$e.Value)
    }
}
function ReadId([string]$p) {
    $f=Join-Path $p 'opsis-wallpaper.json'
    NoLink $f
    [string](Get-Content -LiteralPath $f -Raw | ConvertFrom-Json).WallpaperId
}
function FindRegisteredBase {
    foreach($k in @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{6B53AD88-5B18-4EC3-9A2F-B2AB14408E05}_is1','HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\{6B53AD88-5B18-4EC3-9A2F-B2AB14408E05}_is1')){
        $r=Get-ItemProperty -LiteralPath $k -ErrorAction SilentlyContinue
        if($r -and $r.PSObject.Properties['DisplayVersion'] -and $r.PSObject.Properties['InstallLocation'] -and $r.DisplayVersion -eq '1.4.5' -and $r.InstallLocation -and $r.InstallLocation.TrimEnd('\') -ieq $Target.TrimEnd('\')){return $true}
    }
    return $false
}
function OverlayExpected([string]$id){
    $h=[ordered]@{}
    foreach($f in $m.files.PSObject.Properties){
        if($f.Name.StartsWith("$id/")){$h[$f.Name.Substring($id.Length+1)]=[string]$f.Value}
    }
    [pscustomobject]$h
}
try {
    if($m.status -ne 'REVIEW_ONLY' -or $m.baselineVersion -ne '1.4.5'){throw 'Invalid package.'}
    if(@($m.prototypeFolders).Count -ne 100){throw 'Expected exactly 100 prototype IDs.'}
    $ids=@($m.prototypeFolders|ForEach-Object{$_.id}|Sort-Object -Unique)
    $expectedIds=@(1..100|ForEach-Object{'opsis-100-{0:D3}' -f $_})
    if(Compare-Object $ids $expectedIds){throw 'Unexpected prototype IDs.'}
    foreach($f in $m.files.PSObject.Properties){
        $parts=$f.Name.Split('/')
        if($parts.Count -ne 2){throw 'Invalid media path'}
        foreach($p in $parts){SafeName $p}
        Check (Join-Path $media ($f.Name.Replace('/','\'))) ([string]$f.Value)
    }
    if(!$Target){$default=Join-Path $env:ProgramFiles 'Opsis - Desktop Customization';$Target=Read-Host "OPSIS installation directory (Enter for $default)";if(!$Target){$Target=$default}}
    $Target=[IO.Path]::GetFullPath($Target.Trim('"'))
    if($Target.Contains('"') -or $Target.StartsWith('\\')){throw 'Local installation path required.'}
    $d=Get-Item -LiteralPath $Target
    while($null -ne $d){NoLink $d.FullName;$d=$d.Parent}
    NoLink (Join-Path $Target 'Opsis.exe')
    if(!(Test-Path -LiteralPath (Join-Path $Target 'Opsis.exe') -PathType Leaf)){throw 'Existing OPSIS host required.'}
    if(!(FindRegisteredBase)){throw 'Install the registered compatible 1.4.5 REVIEW base first; no files changed.'}
    if(Get-Process -Name 'Opsis' -ErrorAction SilentlyContinue){throw 'Close OPSIS completely first.'}
    foreach($p in @('wallpapers','wallpapers\packs','wallpapers\packs\opsis-100','wallpaper-addon-backups')){NoLink (Join-Path $Target $p)}
    $pack=Join-Path $Target 'wallpapers\packs\opsis-100'
    if(!(Test-Path -LiteralPath $pack -PathType Container)){throw 'Installed pack missing.'}
    # All unknown folders, including static Christmas, are left in place.
    $seen=@{}
    foreach($d in Get-ChildItem -LiteralPath $pack -Directory -Force){
        NoLink $d.FullName
        if(Test-Path -LiteralPath (Join-Path $d.FullName 'opsis-wallpaper.json') -PathType Leaf){
            $id=ReadId $d.FullName
            if(!$id -or $seen.ContainsKey($id)){throw "Duplicate or empty ID: $id"}
            $seen[$id]=$d.FullName
        }
    }
    $remove=@()
    foreach($p in $m.prototypeFolders){
        SafeName $p.folder
        $dest=Join-Path $pack $p.folder
        if($seen.ContainsKey($p.id) -and $seen[$p.id] -ine $dest){throw "Prototype ID at an unexpected path: $($p.id)"}
        if(Test-Path -LiteralPath $dest){
            if((ReadId $dest) -cne $p.id){throw "Prototype ID mismatch: $dest"}
            ExactTree $dest $p.files
            $remove+=$p.folder
        }
    }
    $cid='opsis-christmas-spectrum'
    $christmas=Join-Path $pack $cid
    if(!(Test-Path -LiteralPath $christmas -PathType Container) -or (ReadId $christmas) -cne $cid){throw 'Animated Christmas missing or unexpected ID.'}
    $old=$m.baselineChristmas
    $new=OverlayExpected $cid
    $newTree=[ordered]@{}
    foreach($e in $old.PSObject.Properties){$newTree[$e.Name]=[string]$e.Value}
    foreach($e in $new.PSObject.Properties){$newTree[$e.Name]=[string]$e.Value}
    $replace=$false
    try{ExactTree $christmas ([pscustomobject]$newTree)}
    catch{ExactTree $christmas $old;$replace=$true}
    $add=@()
    $replaceInox=$false
    $inoxId='opsis-spectrum-inox-rails'
    $allowed=@('opsis-spectrum-inox-rails','opsis-volos-lantern-spectrum','opsis-cinematic-mechanical-time')
    if(Compare-Object @($m.addIds|Sort-Object) @($allowed|Sort-Object)){throw 'Unexpected added IDs.'}
    foreach($id in $allowed){
        $src=Join-Path $media $id
        if((ReadId $src) -cne $id){throw "Staged ID mismatch: $id"}
        ExactTree $src (OverlayExpected $id)
        $dst=Join-Path $pack $id
        if($seen.ContainsKey($id) -and $seen[$id] -ine $dst){throw "ID collision: $id"}
        if(Test-Path -LiteralPath $dst){
            try{ExactTree $dst (OverlayExpected $id)}
            catch{
                if($id -cne $inoxId){throw}
                ExactTree $dst $m.legacyInox
                $replaceInox=$true
            }
        }else{$add+=$id}
    }
    Write-Host "Validated: $($remove.Count) prototypes to archive, $($add.Count) originals to add, Christmas replacement: $replace, Inox MP4 migration: $replaceInox"
    if($DryRun){Write-Host 'DRY RUN: no installed files modified.';exit 0}
    if(!$replace -and !$replaceInox -and $remove.Count -eq 0 -and $add.Count -eq 0){Write-Host 'Already updated and verified.';exit 0}
    $admin=([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if(!$admin){throw 'Run Install.cmd as administrator.'}
    $backup=Join-Path $Target ('wallpaper-addon-backups\curated-146-'+[Guid]::NewGuid().ToString('N'))
    $stage=Join-Path $backup 'stage'
    $saved=Join-Path $backup 'originals'
    New-Item -ItemType Directory -Path $stage,$saved -Force | Out-Null
    $plan=@{target=$Target;pack=$pack;archived=$remove;added=$add;replaceChristmas=$replace;replaceInox=$replaceInox;status='REVIEW_ONLY'}
    $plan|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $backup 'restore-plan.json') -Encoding UTF8
    $moved=@();$installed=@()
    try{
        if($replace){
            Copy-Item -LiteralPath $christmas -Destination (Join-Path $stage $cid) -Recurse
            foreach($e in $new.PSObject.Properties){
                Copy-Item -LiteralPath (Join-Path (Join-Path $media $cid) $e.Name) -Destination (Join-Path (Join-Path $stage $cid) $e.Name) -Force
            }
            ExactTree (Join-Path $stage $cid) ([pscustomobject]$newTree)
        }
        foreach($id in @($add)+@($(if($replaceInox){$inoxId}))){
            if(!$id){continue}
            Copy-Item -LiteralPath (Join-Path $media $id) -Destination (Join-Path $stage $id) -Recurse
            ExactTree (Join-Path $stage $id) (OverlayExpected $id)
        }
        # Recheck the known installed payload before moving; no recursive delete.
        if(Get-Process -Name 'Opsis' -ErrorAction SilentlyContinue){throw 'OPSIS restarted; aborting.'}
        foreach($p in $m.prototypeFolders){
            if($remove -contains $p.folder){ExactTree (Join-Path $pack $p.folder) $p.files}
        }
        if($replace){ExactTree $christmas $old}
        if($replaceInox){ExactTree (Join-Path $pack $inoxId) $m.legacyInox}
        foreach($folder in @($remove)+@($(if($replace){$cid}))+@($(if($replaceInox){$inoxId}))){
            if(!$folder){continue}
            [IO.Directory]::Move((Join-Path $pack $folder),(Join-Path $saved $folder))
            $moved+=$folder
        }
        foreach($folder in @($add)+@($(if($replace){$cid}))+@($(if($replaceInox){$inoxId}))){
            if(!$folder){continue}
            [IO.Directory]::Move((Join-Path $stage $folder),(Join-Path $pack $folder))
            $installed+=$folder
        }
        ExactTree $christmas ([pscustomobject]$newTree)
        foreach($id in $allowed){ExactTree (Join-Path $pack $id) (OverlayExpected $id)}
        foreach($p in $m.prototypeFolders){
            if(Test-Path -LiteralPath (Join-Path $pack $p.folder)){throw "Prototype still active: $($p.folder)"}
        }
        'COMPLETE; originals verified; archived prototypes retained; unknown folders untouched.'|Set-Content -LiteralPath (Join-Path $backup 'COMPLETE.txt')
    }catch{
        $failure=$_
        foreach($folder in $installed){
            try{[IO.Directory]::Move((Join-Path $pack $folder),(Join-Path $backup ('failed-'+$folder)))}catch{Write-Warning "Manual restore needed for $folder"}
        }
        foreach($folder in $moved){
            try{[IO.Directory]::Move((Join-Path $saved $folder),(Join-Path $pack $folder))}catch{Write-Warning "Manual restore needed for $folder in $saved"}
        }
        throw $failure
    }
    Write-Host "Curated update completed. Backup: $backup"
    Write-Host 'REVIEW: base registration remains 1.4.5; Windows playback and standalone EXE not yet certified.'
    exit 0
}catch{Write-Host $_.Exception.Message -ForegroundColor Red;exit 1}

# Read-only verification of the full exact 3800 published payload; no launch.
param([string]$PublishRoot=(Join-Path $PSScriptRoot '../publish'),[string]$ReportPath=(Join-Path $PSScriptRoot 'trusted-build-report.json'))
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $PublishRoot).Path.TrimEnd('\')
$m=Get-Content -LiteralPath $ReportPath -Raw | ConvertFrom-Json
if($m.version -ne '3.6.0.3800' -or $m.sourceCommit -notmatch '^[a-fA-F0-9]{40}$' -or $m.exeSha256 -notmatch '^[a-fA-F0-9]{64}$'){throw 'Invalid build report identity'}
$seen=@{}
foreach($row in @($m.files)){
  if($row.path -notmatch '^[^:/\\]+(?:/[^:/\\]+)*$' -or $row.path -match '(^|/)\.\.?(/|$)' -or $row.sha256 -notmatch '^[a-fA-F0-9]{64}$' -or $seen.ContainsKey($row.path)){throw 'Invalid manifest entry'}
  $seen[$row.path]=$true
  $full=[IO.Path]::GetFullPath((Join-Path $root ($row.path.Replace('/','\'))))
  if(!$full.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Escaping manifest path'}
  $p=$full
  while($p){
    $item=Get-Item -LiteralPath $p -Force
    if($item.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Linked payload path'}
    $p=[IO.Path]::GetDirectoryName($p)
  }
  $item=Get-Item -LiteralPath $full
  if($item.PSIsContainer -or $item.Length -ne $row.bytes -or (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash -ne $row.sha256){throw ('Payload mismatch: '+$row.path)}
}
$actual=@(Get-ChildItem -LiteralPath $root -File -Force -Recurse)
if($actual.Count -ne $seen.Count -or @($actual | Where-Object { !$seen.ContainsKey($_.FullName.Substring($root.Length+1).Replace('\','/')) }).Count){throw 'Unexpected payload files'}
$exe=Get-Item -LiteralPath (Join-Path $root 'Opsis.exe')
$v=$exe.VersionInfo
if(('{0}.{1}.{2}.{3}' -f $v.FileMajorPart,$v.FileMinorPart,$v.FileBuildPart,$v.FilePrivatePart) -ne $m.version -or (Get-FileHash -LiteralPath $exe.FullName -Algorithm SHA256).Hash -ne $m.exeSha256){throw 'EXE mismatch'}
Write-Host ('PASS payload integrity: '+$seen.Count+' files; source '+$m.sourceCommit+'; not physical acceptance')

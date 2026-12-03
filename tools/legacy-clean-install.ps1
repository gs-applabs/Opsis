[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Windows required.' }
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if (([Security.Principal.WindowsPrincipal]::new($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Run without elevation as original desktop user.' }
if ($env:OPSIS_APPDATA) { throw 'Normal user profile required.' }
function Read-LocalPath([string]$Prompt, [bool]$Directory) {
    $raw = (Read-Host $Prompt).Trim().Trim('"')
    if ($raw -notmatch '^[A-Za-z]:\\' -or $raw.Substring(2).Contains(':') -or $raw.Contains('"')) { throw 'Absolute local path required.' }
    $full = [IO.Path]::GetFullPath($raw)
    if (([IO.DriveInfo]::new([IO.Path]::GetPathRoot($full))).DriveType -ne [IO.DriveType]::Fixed) { throw 'Fixed local disk required.' }
    $item = Get-Item -LiteralPath $full
    if ($item.PSIsContainer -ne $Directory) { throw 'Unexpected path type.' }
    $cursor = $item
    while ($null -ne $cursor) {
        if ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked paths refused.' }
        if ($cursor -is [IO.FileInfo]) { $cursor = $cursor.Directory } else { $cursor = $cursor.Parent }
    }
    return $full
}
Write-Host 'Use only the verified U50-or-later candidate, outside the installed old app folder. No uninstall or registry write is performed.'
if ((Read-Host 'Have you independently verified the candidate build and closed Opsis? Type YES').Trim() -cne 'YES') { exit 2 }
$exe = Read-LocalPath 'Verified published Opsis.exe' $false
if ([IO.Path]::GetFileName($exe) -ne 'Opsis.exe' -or (Get-Item -LiteralPath $exe).VersionInfo.FileVersion -ne '3.0.0.3600') { throw 'Expected candidate version 3.0.0.3600.' }
Write-Host ('Candidate SHA256: ' + (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash)
$mode = (Read-Host 'P=prepare backup, R=restore missing files, anything else=cancel').Trim().ToUpperInvariant()
if ($mode -eq 'P') {
    $legacy = Read-LocalPath 'Registered old installation directory' $true
    $setup = Read-LocalPath 'Verified official 2.4.6.1 setup file' $false
    $args = '--prepare-legacy-upgrade "' + $legacy + '" "' + $setup + '"'
} elseif ($mode -eq 'R') {
    $archive = Read-LocalPath 'Original-user archive directory' $true
    $digest = (Read-Host 'Previously recorded manifest SHA256').Trim()
    if ($digest -notmatch '^[a-fA-F0-9]{64}$') { throw 'Expected SHA256 required.' }
    if ((Read-Host 'Only missing files will be restored; type RESTORE to continue').Trim() -cne 'RESTORE') { exit 2 }
    $args = '--restore-legacy-data "' + $archive + '" ' + $digest
} else { exit 2 }
$p = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -ArgumentList $args -PassThru -Wait -NoNewWindow
if ($p.ExitCode -ne 0) { throw ('Candidate refused operation: ' + $p.ExitCode) }
Write-Host 'Candidate completed requested operation. Inspect evidence before proceeding. No installation or uninstallation was invoked.'

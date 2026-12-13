# Windows PowerShell 5.1 parser/contract check only. Never runs the physical recorder.
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../tools/amd-final-qa'
$script = (Resolve-Path (Join-Path $root 'Start-AMD-QA.ps1')).Path
$tokens = $null; $errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($script,[ref]$tokens,[ref]$errors)
if (@($errors).Count -ne 0) { $errors | Write-Host; throw 'Physical QA script has parser errors' }
$parameters = @($ast.ParamBlock.Parameters | ForEach-Object { $_.Name.VariablePath.UserPath })
foreach ($name in @('Mode','TargetVersion','CandidatePath','ExpectedSha256','SourceCommit')) {
    if ($name -notin $parameters) { throw "Missing QA parameter $name" }
}
$tokens=$null; $errors=$null
$null=[System.Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'Verify-3800Payload.ps1'),[ref]$tokens,[ref]$errors)
if (@($errors).Count -ne 0) { $errors | Write-Host; throw 'Payload verification script has parser errors' }
$m = Get-Content -LiteralPath (Join-Path $root 'gate-matrix.json') -Raw | ConvertFrom-Json
$cases = @($m.cases)
if ($cases.Count -ne 57 -or @($cases.id | Sort-Object -Unique).Count -ne 57 -or
    @($cases.group | Sort-Object -Unique).Count -ne 23) { throw 'Physical matrix coverage/identity changed' }
foreach ($version in @('3.0.0.3600','3.6.0.3750','3.6.0.3800')) {
    if ($version -notin $m.supportedVersions) { throw "Missing target $version" }
}
foreach ($id in @('G09-03','G12-04','G18-03')) {
    $row = @($cases | Where-Object { $_.id -eq $id })
    if ($row.Count -ne 1 -or $row[0].mode -ne 'PHYSICAL' -or
        @($row[0].applicableVersions).Count -ne 2 -or '3.6.0.3750' -notin $row[0].applicableVersions -or '3.6.0.3800' -notin $row[0].applicableVersions) { throw "Invalid 3750 case $id" }
}
if ($m.matrix3750Base -notmatch '^[a-fA-F0-9]{40}$') { throw 'Invalid matrix provenance' }
if ($m.matrix3800Base -notmatch '^[a-fA-F0-9]{40} { throw 'Invalid 3800 matrix provenance' }
$only3800=@($cases | Where-Object { $_.PSObject.Properties['applicableVersions'] -and @($_.applicableVersions).Count -eq 1 -and $_.applicableVersions[0] -eq '3.6.0.3800' })
if ($only3800.Count -ne 8 -or @($only3800 | Where-Object { $_.mode -eq 'PHYSICAL' }).Count -ne 7) { throw 'Invalid 3800 extension' }
Write-Host 'PASS Windows PowerShell parser, parameter contract, 57 unique cases and 23 groups; no physical test executed'
) { throw 'Invalid 3800 matrix provenance' }
$only3800=@($cases | Where-Object { $_.PSObject.Properties['applicableVersions'] -and @($_.applicableVersions).Count -eq 1 -and $_.applicableVersions[0] -eq '3.6.0.3800' })
if ($only3800.Count -ne 8 -or @($only3800 | Where-Object { $_.mode -eq 'PHYSICAL' }).Count -ne 7) { throw 'Invalid 3800 extension' }
Write-Host 'PASS Windows PowerShell parser, parameter contract, 57 unique cases and 23 groups; no physical test executed'

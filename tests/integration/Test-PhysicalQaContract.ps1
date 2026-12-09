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
$m = Get-Content -LiteralPath (Join-Path $root 'gate-matrix.json') -Raw | ConvertFrom-Json
$cases = @($m.cases)
if ($cases.Count -ne 49 -or @($cases.id | Sort-Object -Unique).Count -ne 49 -or
    @($cases.group | Sort-Object -Unique).Count -ne 23) { throw 'Physical matrix coverage/identity changed' }
foreach ($version in @('3.0.0.3600','3.6.0.3750')) {
    if ($version -notin $m.supportedVersions) { throw "Missing target $version" }
}
foreach ($id in @('G09-03','G12-04','G18-03')) {
    $row = @($cases | Where-Object { $_.id -eq $id })
    if ($row.Count -ne 1 -or $row[0].mode -ne 'PHYSICAL' -or
        @($row[0].applicableVersions).Count -ne 1 -or $row[0].applicableVersions[0] -ne '3.6.0.3750') { throw "Invalid 3750 case $id" }
}
if ($m.matrix3750Base -notmatch '^[a-fA-F0-9]{40}$') { throw 'Invalid matrix provenance' }
Write-Host 'PASS Windows PowerShell parser, parameter contract, 49 unique cases and 23 groups; no physical test executed'

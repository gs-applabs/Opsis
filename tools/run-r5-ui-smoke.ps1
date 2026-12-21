param(
    [Parameter(Mandatory=$true)][ValidatePattern('^--[a-z-]+$')][string]$Mode,
    [Parameter(Mandatory=$true)][ValidatePattern('^evidence/[a-z-]+$')][string]$Output,
    [ValidateRange(30,300)][int]$Seconds=120
)
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Force $Output | Out-Null
$project='tests/Opsis.RcUiSmoke/Opsis.RcUiSmoke.csproj'
$process=Start-Process -FilePath 'dotnet' -ArgumentList @('run','--project',$project,'-c','Release','--no-build','--',$Output,$Mode) -PassThru -NoNewWindow
try {
    if(-not $process.WaitForExit($Seconds*1000)) {
        try {$process.Kill($true)} catch {Write-Warning $_}
        $process.WaitForExit(10000) | Out-Null
        @{passed=$false; mode=$Mode; reason='process timeout'; limitSeconds=$Seconds} | ConvertTo-Json | Set-Content -Encoding utf8 "$Output/timeout.json"
        Write-Error "UI smoke $Mode exceeded $Seconds seconds; no PASS granted." -ErrorAction Continue
        exit 124
    }
    exit $process.ExitCode
} finally {
    $process.Dispose()
}

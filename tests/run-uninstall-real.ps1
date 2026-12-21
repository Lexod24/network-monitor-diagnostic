$ErrorActionPreference = 'Stop'
if ($env:NSM_REAL_UNINSTALL -cne '1' -or $env:GITHUB_ACTIONS -cne 'true' -or
    $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or !$env:RUNNER_TEMP) {
    Write-Output 'N/A (GitHub-hosted CI only)'
    return
}
$dir = Join-Path $env:RUNNER_TEMP ([guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $dir)
try {
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    & $csc /nologo /out:"$dir\Dummy.exe" "$PSScriptRoot\RealDummy.cs"
    if ($LASTEXITCODE) { throw 'Fixture compile failed' }
    $sources = (Get-ChildItem "$PSScriptRoot\..\src\Uninstall" -Recurse -Filter *.cs -Exclude ApplicationListQuery.cs).FullName
    & $csc /nologo /out:"$dir\Probe.exe" "$PSScriptRoot\RealProbe.cs" $sources
    if ($LASTEXITCODE) { throw 'Probe compile failed' }
    & "$dir\Probe.exe"
    if ($LASTEXITCODE) { throw 'Real scenarios failed' }
}
finally {
    Remove-Item -LiteralPath $dir -Recurse -Force
}

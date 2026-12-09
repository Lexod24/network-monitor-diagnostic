$ErrorActionPreference = 'Stop'
$testDir = $PSScriptRoot
$buildDir = Join-Path ([System.IO.Path]::GetTempPath()) ('NetworkMonitor-LoadLatency-Smoke-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $buildDir
$exe = Join-Path $buildDir 'LoadLatencySmoke.exe'
try {
    & (Join-Path $testDir 'build-test-app.ps1') -exe $exe -LoadLatencySmoke
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Load-test WebView2 smoke test failed.' }
}
finally {
    Remove-Item -LiteralPath $buildDir -Recurse -Force -ErrorAction SilentlyContinue
}

$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'NetworkMonitor.Tests.exe'
& (Join-Path $PSScriptRoot 'build-test-app.ps1') -exe $exe
$testResources = [Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes($exe)).GetManifestResourceNames()
if ($testResources -notcontains 'NetworkMonitorApp.PresentMon.exe') { throw 'PresentMon was not embedded in the application test build.' }
& $exe --self-test
if ($LASTEXITCODE -ne 0) { throw 'One or more self-tests failed.' }

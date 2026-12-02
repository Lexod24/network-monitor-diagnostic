$ErrorActionPreference = 'Stop'
$testDir = $PSScriptRoot
$root = Split-Path -Parent $testDir
$exe = Join-Path $testDir 'NetworkMonitor.Tests.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'The .NET Framework C# compiler was not found.' }
$webview = Join-Path $root 'vendor\WebView2'
$cloudflareSdk = Join-Path $root 'vendor\CloudflareSpeedtest-1.14.1.js'
$brandLogo = Join-Path $root 'assets\NetworkSystemMonitor.png'
if (-not (Test-Path -LiteralPath $brandLogo)) { throw 'The application brand image is missing.' }
$presentMon = Join-Path $root 'vendor\PresentMon-2.6.0-x64.exe'
$presentMonLicense = Join-Path $root 'vendor\PresentMon-LICENSE.txt'
if (-not (Test-Path -LiteralPath $presentMon) -or -not (Test-Path -LiteralPath $presentMonLicense)) { throw 'The pinned frame capture executable or its license is missing.' }
if ((Get-FileHash -Algorithm SHA256 -LiteralPath $presentMon).Hash -ne 'B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF') { throw 'The pinned PresentMon executable hash changed.' }
& $csc /nologo /target:exe /out:"$exe" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Management.dll /reference:System.Web.dll /reference:System.Web.Extensions.dll /reference:System.Security.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:"$webview\Microsoft.Web.WebView2.Core.dll" /reference:"$webview\Microsoft.Web.WebView2.WinForms.dll" /resource:"$webview\Microsoft.Web.WebView2.Core.dll,NetworkMonitorApp.WebView2.Microsoft.Web.WebView2.Core.dll" /resource:"$webview\Microsoft.Web.WebView2.WinForms.dll,NetworkMonitorApp.WebView2.Microsoft.Web.WebView2.WinForms.dll" /resource:"$webview\WebView2Loader.x86.dll,NetworkMonitorApp.WebView2.x86.WebView2Loader.dll" /resource:"$webview\WebView2Loader.x64.dll,NetworkMonitorApp.WebView2.x64.WebView2Loader.dll" /resource:"$cloudflareSdk,NetworkMonitorApp.CloudflareSpeedTest.js" /resource:"$brandLogo,NetworkMonitorApp.BrandLogo.png" /resource:"$root\vendor\PresentMon-2.6.0-x64.exe,NetworkMonitorApp.PresentMon.exe" "$root\src\AppVersion.cs" "$root\src\NativeWifiReader.cs" "$root\src\LoadLatencyTest.cs" "$root\src\AutoUpdater.cs" "$root\src\ConnectionHistoryPage.cs" "$root\src\NetworkMonitor.cs" "$root\src\SpeedTestPage.cs" "$root\src\DiskUsageForm.cs" "$root\src\SystemHealthPage.cs" "$root\src\MemoryManagementPage.cs" "$root\src\TemporaryCleanupPage.cs" "$root\src\GameBoosterPage.cs" "$root\src\InstalledGameCatalog.cs" "$root\src\GameDiscoveryDialog.cs" "$root\src\PresentMonCapture.cs" "$root\src\MemoryAdminHelperClient.cs" "$root\src\Localization.cs" "$root\src\ChatGptPlanClient.cs" "$root\src\AiProviderClient.cs"
if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
$testResources = [Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes($exe)).GetManifestResourceNames()
if ($testResources -notcontains 'NetworkMonitorApp.PresentMon.exe') { throw 'PresentMon was not embedded in the application test build.' }
& $exe --self-test
if ($LASTEXITCODE -ne 0) { throw 'One or more self-tests failed.' }

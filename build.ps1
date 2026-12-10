$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$iconBuilder = Join-Path $root 'tools\build-icon.ps1'
if (-not (Test-Path -LiteralPath $iconBuilder)) { throw 'The reproducible application icon builder is missing.' }
& $iconBuilder
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'The .NET Framework C# compiler was not found.' }
$webview = Join-Path $root 'vendor\WebView2'
$brandLogo = Join-Path $root 'assets\NetworkSystemMonitor.png'
if (-not (Test-Path -LiteralPath $brandLogo)) { throw 'The application brand image is missing.' }
foreach ($required in @('Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.x86.dll', 'WebView2Loader.x64.dll', 'LICENSE.txt', 'NOTICE.txt')) {
    if (-not (Test-Path (Join-Path $webview $required))) { throw "Missing bundled WebView2 component: $required" }
}
if (-not (Test-Path (Join-Path $root 'vendor\CloudflareSpeedtest-1.14.1.js')) -or -not (Test-Path (Join-Path $root 'vendor\CloudflareSpeedtest-LICENSE.txt'))) { throw 'The pinned Cloudflare Speedtest SDK or its license is missing.' }
$sdkHash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $root 'vendor\CloudflareSpeedtest-1.14.1.js')).Hash
if ($sdkHash -ne '18FF2029827F755BAE89D73EDF118BE8BC18B3C6D2D0B46873A7250585EFD3B7') { throw 'The pinned Cloudflare Speedtest SDK source hash changed; review and pin an audited upstream release.' }
$presentMon = Join-Path $root 'vendor\PresentMon-2.6.0-x64.exe'
if (-not (Test-Path -LiteralPath $presentMon) -or -not (Test-Path -LiteralPath (Join-Path $root 'vendor\PresentMon-LICENSE.txt'))) { throw 'The pinned PresentMon executable or its license is missing.' }
if ((Get-FileHash -Algorithm SHA256 -LiteralPath $presentMon).Hash -ne 'B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF') { throw 'The pinned PresentMon executable hash changed.' }
$outDir = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$version = [regex]::Match((Get-Content -Raw (Join-Path $root 'src\AppVersion.cs')), 'AssemblyInformationalVersion\("(?<version>\d+\.\d+\.\d+)"\)').Groups['version'].Value
if ([string]::IsNullOrWhiteSpace($version)) { throw 'Could not read the application version from src\AppVersion.cs.' }
$helperOut = Join-Path $outDir 'MemoryAdminHelper.exe'
$helperArguments = @('/nologo','/target:winexe','/main:NetworkMonitorApp.MemoryAdminHelperProgram',"/out:$helperOut",("/win32manifest:" + (Join-Path $root 'src\MemoryAdminHelper.exe.manifest')),'/reference:System.dll','/reference:System.Core.dll','/reference:System.Windows.Forms.dll') + @((Join-Path $root 'src\AppVersion.cs'),(Join-Path $root 'src\MemoryAdminHelperProgram.cs'))
& $csc @helperArguments
if ($LASTEXITCODE -ne 0) { throw "Memory helper build failed with compiler exit code $LASTEXITCODE." }
$appArguments = @('/nologo','/target:winexe',("/out:" + (Join-Path $outDir 'NetworkMonitor.exe')),("/win32icon:" + (Join-Path $root 'assets\NetworkMonitor.ico')),("/win32manifest:" + (Join-Path $root 'src\NetworkMonitor.exe.manifest')),'/reference:System.dll','/reference:System.Core.dll','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Management.dll','/reference:System.Web.dll','/reference:System.Web.Extensions.dll','/reference:System.Security.dll','/reference:System.IO.Compression.dll','/reference:System.IO.Compression.FileSystem.dll',("/reference:" + (Join-Path $webview 'Microsoft.Web.WebView2.Core.dll')),("/reference:" + (Join-Path $webview 'Microsoft.Web.WebView2.WinForms.dll')),('/resource:' + (Join-Path $webview 'Microsoft.Web.WebView2.Core.dll') + ',NetworkMonitorApp.WebView2.Microsoft.Web.WebView2.Core.dll'),('/resource:' + (Join-Path $webview 'Microsoft.Web.WebView2.WinForms.dll') + ',NetworkMonitorApp.WebView2.Microsoft.Web.WebView2.WinForms.dll'),('/resource:' + (Join-Path $webview 'WebView2Loader.x86.dll') + ',NetworkMonitorApp.WebView2.x86.WebView2Loader.dll'),('/resource:' + (Join-Path $webview 'WebView2Loader.x64.dll') + ',NetworkMonitorApp.WebView2.x64.WebView2Loader.dll'),('/resource:' + (Join-Path $root 'vendor\CloudflareSpeedtest-1.14.1.js') + ',NetworkMonitorApp.CloudflareSpeedTest.js'),('/resource:' + $helperOut + ',NetworkMonitorApp.MemoryAdminHelper.exe'),('/resource:' + $brandLogo + ',NetworkMonitorApp.BrandLogo.png'),('/resource:' + $presentMon + ',NetworkMonitorApp.PresentMon.exe')) + @((Join-Path $root 'src\AppVersion.cs'),(Join-Path $root 'src\NativeWifiReader.cs'),(Join-Path $root 'src\LoadLatencyTest.cs'),(Join-Path $root 'src\AutoUpdater.cs'),(Join-Path $root 'src\ConnectionHistoryPage.cs'),(Join-Path $root 'src\NetworkMonitor.cs'),(Join-Path $root 'src\SpeedTestPage.cs'),(Join-Path $root 'src\DiskUsageForm.cs'),(Join-Path $root 'src\SystemHealthPage.cs'),(Join-Path $root 'src\MemoryManagementPage.cs'),(Join-Path $root 'src\TemporaryCleanupPage.cs'),(Join-Path $root 'src\GameBoosterPage.cs'),(Join-Path $root 'src\InstalledGameCatalog.cs'),(Join-Path $root 'src\GameDiscoveryDialog.cs'),(Join-Path $root 'src\PresentMonCapture.cs'),(Join-Path $root 'src\MemoryAdminHelperClient.cs'),(Join-Path $root 'src\Localization.cs'),(Join-Path $root 'src\ChatGptPlanClient.cs'),(Join-Path $root 'src\AiProviderClient.cs'))
$appArguments += @(& (Join-Path $root 'tools\application-sources.ps1') -Root $root)
& $csc @appArguments
if ($LASTEXITCODE -ne 0) { throw "Build failed with compiler exit code $LASTEXITCODE." }
$embeddedResources = [Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes((Join-Path $outDir 'NetworkMonitor.exe'))).GetManifestResourceNames()
if ($embeddedResources -notcontains 'NetworkMonitorApp.MemoryAdminHelper.exe') { throw 'The elevated memory helper was not embedded in NetworkMonitor.exe.' }
if ($embeddedResources -notcontains 'NetworkMonitorApp.BrandLogo.png') { throw 'The application brand image was not embedded in NetworkMonitor.exe.' }
if ($embeddedResources -notcontains 'NetworkMonitorApp.PresentMon.exe') { throw 'PresentMon was not embedded in NetworkMonitor.exe.' }
if (($embeddedResources | Where-Object { $_ -match 'PawnIO|LibreHardwareMonitor|NetworkMonitorApp\.Sensors\.' }).Count -gt 0) { throw 'The application package must not embed PawnIO or the removed sensor-monitoring library.' }
$distZip = Join-Path $outDir 'NetworkMonitor-Portable.zip'
$repoZip = Join-Path $root 'NetworkMonitor-Portable.zip'
Compress-Archive -Path (Join-Path $outDir 'NetworkMonitor.exe'), (Join-Path $root 'README.txt'), (Join-Path $root 'THIRD-PARTY-NOTICES.txt'), (Join-Path $webview 'LICENSE.txt'), (Join-Path $webview 'NOTICE.txt'), (Join-Path $root 'vendor\CloudflareSpeedtest-LICENSE.txt'), (Join-Path $root 'vendor\PresentMon-LICENSE.txt') -DestinationPath $distZip -Force
Copy-Item -LiteralPath $distZip -Destination $repoZip -Force
if (-not (Test-Path -LiteralPath $distZip) -or (Get-Item -LiteralPath $distZip).Length -lt 10000) { throw 'Portable package was not created correctly.' }
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $repoZip).Hash.ToLowerInvariant()
$manifest = [ordered]@{ version = $version; sha256 = $hash } | ConvertTo-Json -Compress
Set-Content -LiteralPath (Join-Path $root 'update.json') -Value $manifest -Encoding UTF8
$iscc = (Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue).Source
if ([string]::IsNullOrWhiteSpace($iscc)) {
    foreach ($candidate in @(
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 7\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
    )) { if (Test-Path -LiteralPath $candidate) { $iscc = $candidate; break } }
}
if ([string]::IsNullOrWhiteSpace($iscc)) { throw 'Inno Setup 6 or 7 compiler (ISCC.exe) is required to build the installer.' }
& $iscc "/DAppVersion=$version" "/DSourceDir=$root" (Join-Path $root 'installer.iss')
if ($LASTEXITCODE -ne 0) { throw "Installer build failed with compiler exit code $LASTEXITCODE." }
Write-Host "Built $outDir\NetworkMonitor.exe"
Write-Host "Built $helperOut (embedded in the main application)"
Write-Host "Packaged $repoZip"
Write-Host "Built $outDir\NetworkSystemMonitor-Setup-$version.exe"
Write-Host "Generated update manifest for version $version (SHA-256 $hash)"

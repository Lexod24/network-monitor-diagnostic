$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$iconBuilder = Join-Path $root 'tools\build-icon.ps1'
if (-not (Test-Path -LiteralPath $iconBuilder)) { throw 'The reproducible application icon builder is missing.' }
& $iconBuilder
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'The .NET Framework C# compiler was not found.' }
$webview = Join-Path $root 'vendor\WebView2'
foreach ($required in @('Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.x86.dll', 'WebView2Loader.x64.dll', 'LICENSE.txt', 'NOTICE.txt')) {
    if (-not (Test-Path (Join-Path $webview $required))) { throw "Missing bundled WebView2 component: $required" }
}
if (-not (Test-Path (Join-Path $root 'vendor\CloudflareSpeedtest-1.14.1.js')) -or -not (Test-Path (Join-Path $root 'vendor\CloudflareSpeedtest-LICENSE.txt'))) { throw 'The pinned Cloudflare Speedtest SDK or its license is missing.' }
$sensorDir = Join-Path $root 'vendor\LibreHardwareMonitor\0.9.6'
$sensorFiles = @('LibreHardwareMonitorLib.dll','DiskInfoToolkit.dll','RAMSPDToolkit-NDD.dll','HidSharp.dll','BlackSharp.Core.dll','System.Memory.dll','System.Runtime.CompilerServices.Unsafe.dll','System.Buffers.dll','System.Numerics.Vectors.dll')
$sensorHashes = @{
    'LibreHardwareMonitorLib.dll' = '6EBC194316536BA61AF5BE24508AD9FCBB2ECC685E716C12E787C79530F66BF0'
    'DiskInfoToolkit.dll' = '1ACBF51B3C10C51C986CF43021680D34A2E38D9A5BA652BCFA9A1B5F7FC09800'
    'RAMSPDToolkit-NDD.dll' = 'B6882354C7C8EC186617E421507743DBFAE09C5C1FC24CEF76A1D0C0C26651DE'
    'HidSharp.dll' = '79F2BC8DDFF102E6DBEDE84B2C211A3AEA2ED675BF762FA0F02ECB65F61EE812'
    'BlackSharp.Core.dll' = 'CAFB93AFCC8D8A367E21F619673D05C06887D8964867FED1371F02DED1CD3E23'
    'System.Memory.dll' = 'D5E8E4866F9CFA66F7765660F84B210198893E55335487AFE5EBDA342C0E913D'
    'System.Runtime.CompilerServices.Unsafe.dll' = '08CBD7278B66F1E68425A82D4B97181A4130D93E3DD91831407ABA7212CCDACF'
    'System.Buffers.dll' = '2D78D770C9CB997199154AE8C018B9F1D1EFBC86729F7264DDE6DBAD2A12CAC3'
    'System.Numerics.Vectors.dll' = '20C2FA81B8C70D651099D762954F285FD4F942E63B2D7217C145DAB8D4B2F4C9'
}
foreach ($sensorFile in $sensorFiles) {
    $sensorPath = Join-Path $sensorDir $sensorFile
    if (-not (Test-Path -LiteralPath $sensorPath)) { throw "Missing pinned hardware-sensor component: $sensorPath" }
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $sensorPath).Hash -ne $sensorHashes[$sensorFile]) { throw "Hardware-sensor component hash mismatch: $sensorFile" }
}
$sdkHash = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $root 'vendor\CloudflareSpeedtest-1.14.1.js')).Hash
if ($sdkHash -ne '18FF2029827F755BAE89D73EDF118BE8BC18B3C6D2D0B46873A7250585EFD3B7') { throw 'The pinned Cloudflare Speedtest SDK source hash changed; review and pin an audited upstream release.' }
$outDir = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$version = [regex]::Match((Get-Content -Raw (Join-Path $root 'src\AppVersion.cs')), 'AssemblyInformationalVersion\("(?<version>\d+\.\d+\.\d+)"\)').Groups['version'].Value
if ([string]::IsNullOrWhiteSpace($version)) { throw 'Could not read the application version from src\AppVersion.cs.' }
$helperOut = Join-Path $outDir 'MemoryAdminHelper.exe'
$sensorResources = @($sensorFiles | ForEach-Object { '/resource:' + (Join-Path $sensorDir $_) + ',NetworkMonitorApp.Sensors.' + $_ })
$helperArguments = @('/nologo','/target:winexe','/main:NetworkMonitorApp.MemoryAdminHelperProgram',"/out:$helperOut",("/win32manifest:" + (Join-Path $root 'src\MemoryAdminHelper.exe.manifest')),'/reference:System.dll','/reference:System.Core.dll','/reference:System.Management.dll','/reference:System.Windows.Forms.dll') + $sensorResources + @((Join-Path $root 'src\AppVersion.cs'),(Join-Path $root 'src\HardwareSensorPolicy.cs'),(Join-Path $root 'src\MemoryAdminHelperProgram.cs'))
& $csc @helperArguments
if ($LASTEXITCODE -ne 0) { throw "Memory helper build failed with compiler exit code $LASTEXITCODE." }
$appArguments = @('/nologo','/target:winexe',("/out:" + (Join-Path $outDir 'NetworkMonitor.exe')),("/win32icon:" + (Join-Path $root 'assets\NetworkMonitor.ico')),("/win32manifest:" + (Join-Path $root 'src\NetworkMonitor.exe.manifest')),'/reference:System.dll','/reference:System.Core.dll','/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll','/reference:System.Management.dll','/reference:System.Web.dll','/reference:System.Web.Extensions.dll','/reference:System.Security.dll','/reference:System.IO.Compression.dll','/reference:System.IO.Compression.FileSystem.dll',("/reference:" + (Join-Path $webview 'Microsoft.Web.WebView2.Core.dll')),("/reference:" + (Join-Path $webview 'Microsoft.Web.WebView2.WinForms.dll')),('/resource:' + (Join-Path $webview 'Microsoft.Web.WebView2.Core.dll') + ',NetworkMonitorApp.WebView2.Microsoft.Web.WebView2.Core.dll'),('/resource:' + (Join-Path $webview 'Microsoft.Web.WebView2.WinForms.dll') + ',NetworkMonitorApp.WebView2.Microsoft.Web.WebView2.WinForms.dll'),('/resource:' + (Join-Path $webview 'WebView2Loader.x86.dll') + ',NetworkMonitorApp.WebView2.x86.WebView2Loader.dll'),('/resource:' + (Join-Path $webview 'WebView2Loader.x64.dll') + ',NetworkMonitorApp.WebView2.x64.WebView2Loader.dll'),('/resource:' + (Join-Path $root 'vendor\CloudflareSpeedtest-1.14.1.js') + ',NetworkMonitorApp.CloudflareSpeedTest.js'),('/resource:' + $helperOut + ',NetworkMonitorApp.MemoryAdminHelper.exe')) + @((Join-Path $root 'src\AppVersion.cs'),(Join-Path $root 'src\HardwareSensorPolicy.cs'),(Join-Path $root 'src\NativeWifiReader.cs'),(Join-Path $root 'src\LoadLatencyTest.cs'),(Join-Path $root 'src\AutoUpdater.cs'),(Join-Path $root 'src\NetworkMonitor.cs'),(Join-Path $root 'src\SpeedTestPage.cs'),(Join-Path $root 'src\SystemHealthPage.cs'),(Join-Path $root 'src\MemoryManagementPage.cs'),(Join-Path $root 'src\TemporaryCleanupPage.cs'),(Join-Path $root 'src\MemoryAdminHelperClient.cs'),(Join-Path $root 'src\Localization.cs'),(Join-Path $root 'src\ChatGptPlanClient.cs'),(Join-Path $root 'src\AiProviderClient.cs'))
& $csc @appArguments
if ($LASTEXITCODE -ne 0) { throw "Build failed with compiler exit code $LASTEXITCODE." }
$embeddedResources = [Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes((Join-Path $outDir 'NetworkMonitor.exe'))).GetManifestResourceNames()
if ($embeddedResources -notcontains 'NetworkMonitorApp.MemoryAdminHelper.exe') { throw 'The elevated memory helper was not embedded in NetworkMonitor.exe.' }
$distZip = Join-Path $outDir 'NetworkMonitor-Portable.zip'
$repoZip = Join-Path $root 'NetworkMonitor-Portable.zip'
Compress-Archive -Path (Join-Path $outDir 'NetworkMonitor.exe'), (Join-Path $root 'README.txt'), (Join-Path $root 'THIRD-PARTY-NOTICES.txt'), (Join-Path $webview 'LICENSE.txt'), (Join-Path $webview 'NOTICE.txt'), (Join-Path $root 'vendor\CloudflareSpeedtest-LICENSE.txt') -DestinationPath $distZip -Force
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

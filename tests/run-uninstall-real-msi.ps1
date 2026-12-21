$ErrorActionPreference = 'Stop'
if ($env:NSM_REAL_UNINSTALL -cne '1' -or $env:GITHUB_ACTIONS -cne 'true' -or
    $env:RUNNER_ENVIRONMENT -cne 'github-hosted' -or !$env:RUNNER_TEMP) {
    Write-Output 'N/A (GitHub-hosted CI only)'
    return
}
foreach ($tool in 'candle.exe','light.exe') {
    $bin = Get-Command $tool -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (!$bin) { throw "Missing $tool (WiX 3.14.1.8722 required)" }
    $version = (Get-Item $bin.Source).VersionInfo.FileVersionRaw
    if (!$version) {
        $v = (Get-Item $bin.Source).VersionInfo
        $version = "$($v.FileMajorPart).$($v.FileMinorPart).$($v.FileBuildPart).$($v.FilePrivatePart)"
    }
    Write-Output "$tool $version"
    if ("$version" -ne '3.14.1.8722') { throw "Expected $tool 3.14.1.8722" }
}
$dir = Join-Path $env:RUNNER_TEMP ([guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $dir)
$installer = "$env:WINDIR\System32\msiexec.exe"
function Invoke-FixtureMsi($command) {
    $p = Start-Process $installer -ArgumentList "$command /qn /norestart" -PassThru -WindowStyle Hidden
    if (!$p.WaitForExit(30000)) { throw 'Fixture setup/cleanup timeout' }
    $p.ExitCode
}
Push-Location $dir
try {
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $sources = (Get-ChildItem "$PSScriptRoot\..\src\Uninstall" -Recurse -Filter *.cs -Exclude ApplicationListQuery.cs).FullName
    & $csc /nologo /out:Probe.exe "$PSScriptRoot\RealMsi.cs" $sources
    if ($LASTEXITCODE) { throw 'Probe compile failed' }
    Set-Content marker.txt 'NSM Test'
    $failed = 0
    foreach ($case in 'Absent','MissingKey','Release','Race','Normal') {
        "CASE $case"
        $id = [guid]::NewGuid()
        $token = $id.ToString('N')
        $code = $id.ToString('B').ToUpperInvariant()
        $folder = Join-Path $env:LOCALAPPDATA "NSM-Test-$token"
        $key = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$code"
        $mark = "HKCU:\Software\NSM-Test-$token"
        if ((Test-Path $folder) -or (Test-Path $key) -or (Test-Path $mark)) { throw 'Fixture collision' }
        & candle.exe -nologo "-dCode=$code" "-dToken=$token" "$PSScriptRoot\RealMsi.wxs"
        if ($LASTEXITCODE) { throw 'candle failed' }
        & light.exe -nologo -out "$token.msi" RealMsi.wixobj
        if ($LASTEXITCODE) { throw 'light failed' }
        try {
            $rc = Invoke-FixtureMsi "/i $token.msi"
            "install=$rc"
            if ($rc) { throw 'Install failed' }
            $probe = Start-Process .\Probe.exe -ArgumentList "$case $code" -NoNewWindow -PassThru
            if (!$probe.WaitForExit(60000)) { throw 'Probe timeout (possible UI)' }
            if ($probe.ExitCode) { $failed++ }
        } finally {
            $rc = Invoke-FixtureMsi "/x $code"
            "cleanup=$rc"
            if ($rc -notin 0,1605) { throw 'Cleanup failed' }
            foreach ($target in $folder,$key,$mark) {
                if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
            }
        }
    }
    if ($failed) { throw "$failed MSI scenarios failed" }
} finally {
    Pop-Location
    Remove-Item -LiteralPath $dir -Recurse -Force
}

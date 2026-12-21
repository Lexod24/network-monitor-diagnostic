$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$invoke = Join-Path $root 'tools\invoke-csc.ps1'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$old = $env:TEMP
$box = Join-Path $old ("rsp " + [char]0x0219 + [guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $box)
try {
    $env:TEMP = $box
    Push-Location $box
    try {
        $manifest = Join-Path $root 'tools\application-sources.ps1'
        $absolute = @(& $manifest -Root $root)
        Push-Location $root
        try { $expected = & $manifest -Root $root | ForEach-Object { (Resolve-Path -LiteralPath $_).Path } }
        finally { Pop-Location }
        if (Compare-Object $expected $absolute) { throw 'Source set changed' }
        "PASS sources $($absolute.Count)"
        $files = foreach ($i in 1..320) {
            $file = Join-Path $box (('x' * 110) + "$i.cs")
            [IO.File]::WriteAllText($file, "class Test$i {}")
            $file
        }
        if (($files -join ' ').Length -le 32767) { throw 'Insufficient command length' }
        $out = Join-Path $box 'sample library.dll'
        $duplicate = $files[0]
        $log = & $invoke $csc /nologo /target:library "/out:$out" @files $duplicate
        if ($log -or !(Test-Path -LiteralPath $out)) { throw "Compile or duplicate: $log" }
        'PASS spaces, Unicode, length, duplicate, foreign directory'
        foreach ($mode in 'missing','invalid') {
            $src = Join-Path $box "$mode.cs"
            if ($mode -eq 'invalid') { [IO.File]::WriteAllText($src, 'class {') }
            $errorText = ''
            try { & $invoke $csc /nologo /target:library $src | Out-Null }
            catch { $errorText = $_.Exception.Message }
            if (!$errorText -or ($mode -eq 'missing' -and !$errorText.Contains('missing.cs'))) { throw "Expected $mode error" }
            if (Get-ChildItem -LiteralPath $box -Filter '*.rsp') { throw 'Response file leaked' }
            "PASS $mode cleanup"
        }
    } finally { Pop-Location }
} finally {
    $env:TEMP = $old
    Remove-Item -LiteralPath $box -Recurse -Force
}

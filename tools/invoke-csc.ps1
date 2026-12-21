$ErrorActionPreference = 'Stop'
$compiler = $args[0]
$sources = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$lines = foreach ($argument in $args[1..($args.Count - 1)]) {
    if ($argument -match '[\r\n]') { throw 'Invalid compiler argument' }
    if (!$argument.StartsWith('/')) {
        $argument = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($argument)
        if (![IO.File]::Exists($argument)) { throw "Missing source: $argument" }
        if (!$sources.Add($argument)) { continue }
    }
    '"' + $argument.Replace('"','\"') + '"'
}
$rsp = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N') + '.rsp')
try {
    [IO.File]::WriteAllLines($rsp, [string[]]$lines, [Text.UTF8Encoding]::new($true))
    & $compiler "@$rsp"
    if ($LASTEXITCODE) { throw "Compiler failed with exit code $LASTEXITCODE" }
} finally {
    [IO.File]::Delete($rsp)
}

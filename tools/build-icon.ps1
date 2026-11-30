$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$sourcePath = Join-Path $root 'assets\NetworkSystemMonitor.png'
$iconPath = Join-Path $root 'assets\NetworkMonitor.ico'
$sizes = @(16, 24, 32, 48, 64, 128, 256)
if (-not (Test-Path -LiteralPath $sourcePath)) { throw "Icon source not found: $sourcePath" }

$source = [System.Drawing.Bitmap]::FromFile($sourcePath)
$frames = New-Object System.Collections.Generic.List[object]
try {
    foreach ($size in $sizes) {
        $bitmap = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
                $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
                $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
                $graphics.DrawImage($source, 0, 0, $size, $size)
            } finally { $graphics.Dispose() }

            $buffer = New-Object System.IO.MemoryStream
            try {
                $bitmap.Save($buffer, [System.Drawing.Imaging.ImageFormat]::Png)
                $frames.Add([pscustomobject]@{ Size = $size; Bytes = $buffer.ToArray() })
            } finally { $buffer.Dispose() }
        } finally { $bitmap.Dispose() }
    }
} finally { $source.Dispose() }

$stream = [System.IO.File]::Create($iconPath)
try {
    $writer = New-Object System.IO.BinaryWriter($stream)
    try {
        $writer.Write([UInt16]0)
        $writer.Write([UInt16]1)
        $writer.Write([UInt16]$frames.Count)
        $offset = 6 + (16 * $frames.Count)
        foreach ($frame in $frames) {
            $dimension = if ($frame.Size -eq 256) { [byte]0 } else { [byte]$frame.Size }
            $writer.Write($dimension)
            $writer.Write($dimension)
            $writer.Write([byte]0)
            $writer.Write([byte]0)
            $writer.Write([UInt16]1)
            $writer.Write([UInt16]32)
            $writer.Write([UInt32]$frame.Bytes.Length)
            $writer.Write([UInt32]$offset)
            $offset += $frame.Bytes.Length
        }
        foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Bytes) }
    } finally { $writer.Dispose() }
} finally { $stream.Dispose() }

Write-Host "Generated $iconPath with $($frames.Count) sizes: $($sizes -join ', ') px"

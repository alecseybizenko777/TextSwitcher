$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$project = Split-Path -Parent $PSScriptRoot
foreach ($name in @('TextSwitcher', 'icon_dark_on', 'icon_white_off', 'icon_white_on')) {
$path = Join-Path $project ('src\winui\Assets\' + $name + '.ico')
$source = [IO.File]::ReadAllBytes($path)
$count = [BitConverter]::ToUInt16($source, 4)
$png = $null
for ($i = 0; $i -lt $count; $i++) {
    $entry = 6 + 16 * $i
    if ($source[$entry] -eq 0 -and $source[$entry + 1] -eq 0) {
        $length = [BitConverter]::ToUInt32($source, $entry + 8)
        $offset = [BitConverter]::ToUInt32($source, $entry + 12)
        $png = New-Object byte[] $length
        [Array]::Copy($source, [int]$offset, $png, 0, [int]$length)
        break
    }
}
if ($null -eq $png) { throw 'The 256 px source icon was not found.' }
$sourceStream = [IO.MemoryStream]::new($png)
$bitmap = [System.Drawing.Bitmap]::new($sourceStream)
$images = @()
try {
    foreach ($size in @(16, 20, 24, 32, 40, 48, 64, 256)) {
        $scaled = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            $graphics = [System.Drawing.Graphics]::FromImage($scaled)
            try {
                $graphics.Clear([System.Drawing.Color]::Transparent)
                $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
                $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
                $graphics.DrawImage($bitmap, 0, 0, $size, $size)
            }
            finally { $graphics.Dispose() }
            $stream = [IO.MemoryStream]::new()
            try {
                $scaled.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
                $images += [PSCustomObject]@{ Size = $size; Bytes = $stream.ToArray() }
            }
            finally { $stream.Dispose() }
        }
        finally { $scaled.Dispose() }
    }
}
finally {
    $bitmap.Dispose()
    $sourceStream.Dispose()
}
$output = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($output)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($image in $images) {
        $writer.Write([byte]($image.Size % 256))
        $writer.Write([byte]($image.Size % 256))
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$image.Bytes.Length)
        $writer.Write([uint32]$offset)
        $offset += $image.Bytes.Length
    }
    foreach ($image in $images) { $writer.Write([byte[]]$image.Bytes) }
    [IO.File]::WriteAllBytes($path, $output.ToArray())
}
finally {
    $writer.Dispose()
    $output.Dispose()
}
Write-Output "Wrote $($images.Count) sizes for $name."
}



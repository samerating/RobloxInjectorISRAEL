Add-Type -AssemblyName System.Drawing

function Get-StarPoints {
    param([float]$cx, [float]$cy, [float]$r, [float]$offset)
    $pts = @()
    foreach ($deg in @(-90, 30, 150)) {
        $rad = ($deg + $offset) * [Math]::PI / 180
        $pts += New-Object System.Drawing.PointF(($cx + [Math]::Cos($rad) * $r), ($cy + [Math]::Sin($rad) * $r))
    }
    return $pts
}

function Make-PngBytes {
    param([int]$size)
    $bmp = New-Object System.Drawing.Bitmap($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.Clear([System.Drawing.Color]::FromArgb(18, 22, 31))

    $cx = $size / 2.0
    $cy = $size / 2.0
    $ring = $size * 0.43
    $star = $size * 0.30
    $penW = [Math]::Max(1, [int]($size * 0.035))

    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(27, 33, 46))
    $g.FillEllipse($bgBrush, [float]($cx - $ring), [float]($cy - $ring), [float]($ring * 2), [float]($ring * 2))

    $ringPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(36, 84, 185), $penW)
    $g.DrawEllipse($ringPen, [float]($cx - $ring), [float]($cy - $ring), [float]($ring * 2), [float]($ring * 2))

    $blue = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(36, 84, 185))
    $whitePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(245, 245, 245), $penW)
    $whitePen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round

    $a = Get-StarPoints $cx $cy $star 0
    $b = Get-StarPoints $cx $cy $star 180

    $g.FillPolygon($blue, $a)
    $g.FillPolygon($blue, $b)
    $g.DrawPolygon($whitePen, $a)
    $g.DrawPolygon($whitePen, $b)

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()
    $g.Dispose()
    $bmp.Dispose()
    $ms.Dispose()
    return $bytes
}

$sizes = @(16, 32, 48, 64, 128, 256)
$images = @()
foreach ($s in $sizes) {
    $images += ,(Make-PngBytes $s)
}

$count = $sizes.Count
$headerSize = 6 + $count * 16
$offset = $headerSize
$entries = New-Object System.IO.MemoryStream
$data = New-Object System.IO.MemoryStream

for ($i = 0; $i -lt $count; $i++) {
    $bytes = $images[$i]
    $w = if ($sizes[$i] -eq 256) { 0 } else { $sizes[$i] }
    $h = $w
    $bw = [BitConverter]::GetBytes([byte]$w)
    $bh = [BitConverter]::GetBytes([byte]$h)
    $zero = [BitConverter]::GetBytes([byte]0)
    $planes = [BitConverter]::GetBytes([UInt16]1)
    $bpp = [BitConverter]::GetBytes([UInt16]32)
    $sizeBytes = [BitConverter]::GetBytes([UInt32]$bytes.Length)
    $offsetBytes = [BitConverter]::GetBytes([UInt32]$offset)

    $entries.Write($bw, 0, 1)
    $entries.Write($bh, 0, 1)
    $entries.Write($zero, 0, 1)
    $entries.Write($zero, 0, 1)
    $entries.Write($planes, 0, 2)
    $entries.Write($bpp, 0, 2)
    $entries.Write($sizeBytes, 0, 4)
    $entries.Write($offsetBytes, 0, 4)

    $data.Write($bytes, 0, $bytes.Length)
    $offset += $bytes.Length
}

$reserved = [BitConverter]::GetBytes([UInt16]0)
$type = [BitConverter]::GetBytes([UInt16]1)
$countBytes = [BitConverter]::GetBytes([UInt16]$count)

$out = New-Object System.IO.MemoryStream
$out.Write($reserved, 0, 2)
$out.Write($type, 0, 2)
$out.Write($countBytes, 0, 2)
$entryBytes = $entries.ToArray()
$out.Write($entryBytes, 0, $entryBytes.Length)
$dataBytes = $data.ToArray()
$out.Write($dataBytes, 0, $dataBytes.Length)

$path = Join-Path $PSScriptRoot 'RobloxInjector.ico'
[IO.File]::WriteAllBytes($path, $out.ToArray())
"icon=$path size=$((Get-Item $path).Length)"

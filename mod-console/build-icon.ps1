# 生成多尺寸应用图标 app.ico（深色底 + 琥珀六边形 + S）
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$out = Join-Path $PSScriptRoot 'app.ico'
$tmp = Join-Path $PSScriptRoot '.tmp'
if (-not (Test-Path -LiteralPath $tmp)) { New-Item -ItemType Directory -Path $tmp -Force | Out-Null }

function New-IconPng([int]$size, [string]$path) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [math]::Max(1, [int]($size * 0.06))
    $r = [System.Drawing.RectangleF]::new($pad, $pad, $size - 2 * $pad, $size - 2 * $pad)
    $rad = $size * 0.22
    $gp = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $rad * 2
    $gp.AddArc($r.X, $r.Y, $d, $d, 180, 90)
    $gp.AddArc($r.Right - $d, $r.Y, $d, $d, 270, 90)
    $gp.AddArc($r.Right - $d, $r.Bottom - $d, $d, $d, 0, 90)
    $gp.AddArc($r.X, $r.Bottom - $d, $d, $d, 90, 90)
    $gp.CloseFigure()

    $lg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($r,
        [System.Drawing.Color]::FromArgb(255, 34, 26, 20), [System.Drawing.Color]::FromArgb(255, 10, 9, 11), 90.0)
    $g.FillPath($lg, $gp)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(150, 255, 170, 90), [math]::Max(1, $size / 64))
    $g.DrawPath($pen, $gp)

    $cx = $size / 2; $cy = $size / 2; $hr = $size * 0.32
    $hp = New-Object System.Drawing.Drawing2D.GraphicsPath
    for ($i = 0; $i -lt 6; $i++) {
        $a = [math]::PI / 6 + $i * [math]::PI / 3
        $x = $cx + $hr * [math]::Cos($a); $y = $cy + $hr * [math]::Sin($a)
        if ($i -eq 0) { $hp.AddLine($x, $y, $x, $y) } else { $hp.AddLine($hp.GetLastPoint(), ([System.Drawing.PointF]::new($x, $y))) }
    }
    $hp.CloseFigure()
    $hx = [System.Drawing.RectangleF]::new($cx - $hr, $cy - $hr, $hr * 2, $hr * 2)
    $hg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($hx,
        [System.Drawing.Color]::FromArgb(255, 255, 200, 120), [System.Drawing.Color]::FromArgb(255, 214, 88, 24), 90.0)
    $g.FillPath($hg, $hp)
    $hp2 = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(110, 255, 235, 205), [math]::Max(1, $size / 96))
    $g.DrawPath($hp2, $hp)

    if ($size -ge 24) {
        $f = New-Object System.Drawing.Font('Segoe UI', ($size * 0.34), [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
        $sf = New-Object System.Drawing.StringFormat
        $sf.Alignment = [System.Drawing.StringAlignment]::Center
        $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
        $br = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 32, 16, 5))
        $g.DrawString('S', $f, $br, ([System.Drawing.RectangleF]::new(0, 0, $size, $size)), $sf)
        $f.Dispose(); $sf.Dispose(); $br.Dispose()
    }

    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    $lg.Dispose(); $hg.Dispose(); $pen.Dispose(); $hp2.Dispose(); $gp.Dispose(); $hp.Dispose()
}

$sizes = @(256, 48, 32, 16)
$pngs = @()
foreach ($s in $sizes) {
    $p = Join-Path $tmp ("icon-$s.png")
    New-IconPng $s $p
    $pngs += ,@($s, [IO.File]::ReadAllBytes($p))
}

$count = $pngs.Count
$offset = 6 + 16 * $count
$ms = New-Object IO.MemoryStream
$bw = New-Object IO.BinaryWriter($ms)
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$count)
foreach ($item in $pngs) {
    $size = $item[0]; $bytes = $item[1]
    $dim = if ($size -ge 256) { 0 } else { $size }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$bytes.Length); $bw.Write([UInt32]$offset)
    $offset += $bytes.Length
}
foreach ($item in $pngs) { $bw.Write($item[1]) }
$bw.Flush()
[IO.File]::WriteAllBytes($out, $ms.ToArray())
$bw.Dispose(); $ms.Dispose()
"icon: $out  $((Get-Item $out).Length) bytes"

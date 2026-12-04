#requires -version 5.1
<#
    生成应用图标：圆角渐变底 + 白色月牙 + 星芒。
    输出到 res/：app.ico（文件图标）、tray-normal.png / tray-muted.png（托盘）、
    brand.png（界面内）、icon-256.png（安装向导大图）。
#>
[CmdletBinding()]
param(
    [string]$OutDir = ''
)

Add-Type -AssemblyName System.Drawing

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path (Split-Path -Parent $PSScriptRoot) 'res'
}

function New-RoundedPath {
    param([single]$X, [single]$Y, [single]$W, [single]$H, [single]$R)
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $R * 2
    $p.AddArc($X, $Y, $d, $d, 180, 90)
    $p.AddArc($X + $W - $d, $Y, $d, $d, 270, 90)
    $p.AddArc($X + $W - $d, $Y + $H - $d, $d, $d, 0, 90)
    $p.AddArc($X, $Y + $H - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-SparklePath {
    param([single]$Cx, [single]$Cy, [single]$R)
    $q = $R * 0.30
    $pts = @(
        (New-Object System.Drawing.PointF([single]($Cx), [single]($Cy - $R))),
        (New-Object System.Drawing.PointF([single]($Cx + $q), [single]($Cy - $q))),
        (New-Object System.Drawing.PointF([single]($Cx + $R), [single]($Cy))),
        (New-Object System.Drawing.PointF([single]($Cx + $q), [single]($Cy + $q))),
        (New-Object System.Drawing.PointF([single]($Cx), [single]($Cy + $R))),
        (New-Object System.Drawing.PointF([single]($Cx - $q), [single]($Cy + $q))),
        (New-Object System.Drawing.PointF([single]($Cx - $R), [single]($Cy))),
        (New-Object System.Drawing.PointF([single]($Cx - $q), [single]($Cy - $q)))
    )
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddPolygon($pts)
    $p.CloseFigure()
    return $p
}

function Draw-Icon {
    param([int]$Size, [switch]$Muted)

    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    $k = $Size / 64.0
    $bg = New-RoundedPath ([single](1.5 * $k)) ([single](1.5 * $k)) ([single](61 * $k)) ([single](61 * $k)) ([single](15 * $k))
    $g.SetClip($bg)

    if ($Muted) {
        $c1 = [System.Drawing.Color]::FromArgb(255, 74, 84, 110)
        $c2 = [System.Drawing.Color]::FromArgb(255, 34, 40, 58)
    } else {
        $c1 = [System.Drawing.Color]::FromArgb(255, 96, 130, 255)
        $c2 = [System.Drawing.Color]::FromArgb(255, 44, 79, 214)
    }
    $gb = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.RectangleF([single]0, [single]0, [single]$Size, [single]$Size)), $c1, $c2, 50)
    $g.FillRectangle($gb, 0, 0, $Size, $Size)

    $outer = New-Object System.Drawing.Drawing2D.GraphicsPath
    $outer.AddEllipse([single]((29 - 17) * $k), [single]((35 - 17) * $k), [single](34 * $k), [single](34 * $k))
    $cut = New-Object System.Drawing.Drawing2D.GraphicsPath
    $cut.AddEllipse([single]((41 - 16) * $k), [single]((24 - 16) * $k), [single](32 * $k), [single](32 * $k))
    $moon = New-Object System.Drawing.Region($outer)
    $moon.Exclude($cut)
    $g.FillRegion([System.Drawing.Brushes]::White, $moon)

    $sparkColor = [System.Drawing.Color]::FromArgb(255, 255, 226, 150)
    $sparkBrush = New-Object System.Drawing.SolidBrush($sparkColor)
    if ($Size -ge 24) {
        $s1 = New-SparklePath ([single](48 * $k)) ([single](17 * $k)) ([single](6.6 * $k))
        $g.FillPath($sparkBrush, $s1)
        $s2 = New-SparklePath ([single](54 * $k)) ([single](37 * $k)) ([single](3.9 * $k))
        $g.FillPath($sparkBrush, $s2)
        $s3 = New-SparklePath ([single](41 * $k)) ([single](8 * $k)) ([single](2.6 * $k))
        $g.FillPath($sparkBrush, $s3)
    }

    if ($Muted) {
        $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 255, 106, 106), [single](5.0 * $k))
        $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        $g.DrawLine($pen, [single](14 * $k), [single](50 * $k), [single](50 * $k), [single](14 * $k))
        $pen.Dispose()
    }

    $g.ResetClip()
    $g.Dispose()
    $gb.Dispose()
    $sparkBrush.Dispose()
    return $bmp
}

function Get-PngBytes {
    param($Bitmap)
    $ms = New-Object System.IO.MemoryStream
    $Bitmap.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return $ms.ToArray()
}

function Get-BmpFrameBytes {
    param($Bitmap)
    $w = $Bitmap.Width
    $h = $Bitmap.Height
    $rect = New-Object System.Drawing.Rectangle(0, 0, $w, $h)
    $data = $Bitmap.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly,
        [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $stride = $data.Stride
    $buf = New-Object byte[] ($stride * $h)
    [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $buf, 0, $buf.Length)
    $Bitmap.UnlockBits($data)

    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([int32]40)
    $bw.Write([int32]$w)
    $bw.Write([int32]($h * 2))
    $bw.Write([int16]1)
    $bw.Write([int16]32)
    $bw.Write([int32]0); $bw.Write([int32]0); $bw.Write([int32]0)
    $bw.Write([int32]0); $bw.Write([int32]0); $bw.Write([int32]0)
    for ($y = $h - 1; $y -ge 0; $y--) {
        $bw.Write($buf, $y * $stride, $w * 4)
    }
    $maskRow = [int]([math]::Floor(($w + 31) / 32) * 4)
    $bw.Write((New-Object byte[] ($maskRow * $h)))
    $bw.Flush()
    return $ms.ToArray()
}

function New-IcoFile {
    param([array]$Frames, [string]$Path)
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    $bw.Write([uint16]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]$Frames.Count)
    $offset = 6 + 16 * $Frames.Count
    foreach ($f in $Frames) {
        $dim = if ($f.Size -ge 256) { [byte]0 } else { [byte]$f.Size }
        $bw.Write($dim)
        $bw.Write($dim)
        $bw.Write([byte]0)
        $bw.Write([byte]0)
        $bw.Write([uint16]1)
        $bw.Write([uint16]32)
        $bw.Write([uint32]$f.Bytes.Length)
        $bw.Write([uint32]$offset)
        $offset += $f.Bytes.Length
    }
    foreach ($f in $Frames) { $bw.Write([byte[]]$f.Bytes) }
    $bw.Flush()
    [System.IO.File]::WriteAllBytes($Path, $ms.ToArray())
}

if (-not (Test-Path -LiteralPath $OutDir)) {
    New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
}

$bmpSizes = @(16, 20, 24, 32, 40, 48)
$pngSizes = @(128, 256)

foreach ($variant in @(@{ Name = 'app.ico'; Muted = $false })) {
    $frames = @()
    foreach ($s in $bmpSizes) {
        $bmp = Draw-Icon -Size $s -Muted:$variant.Muted
        $frames += @{ Size = $s; Bytes = [byte[]](Get-BmpFrameBytes $bmp) }
        $bmp.Dispose()
    }
    foreach ($s in $pngSizes) {
        $bmp = Draw-Icon -Size $s -Muted:$variant.Muted
        $frames += @{ Size = $s; Bytes = [byte[]](Get-PngBytes $bmp) }
        $bmp.Dispose()
    }
    New-IcoFile -Frames $frames -Path (Join-Path $OutDir $variant.Name)
    Write-Host ('  -> ' + $variant.Name)
}

$runtime = @(
    @{ Name = 'tray-normal.png'; Size = 32; Muted = $false },
    @{ Name = 'tray-muted.png';  Size = 32; Muted = $true },
    @{ Name = 'brand.png';       Size = 64; Muted = $false },
    @{ Name = 'icon-256.png';    Size = 256; Muted = $false }
)
foreach ($r in $runtime) {
    $bmp = Draw-Icon -Size $r.Size -Muted:$r.Muted
    $bmp.Save((Join-Path $OutDir $r.Name), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host ('  -> ' + $r.Name)
}

$icoPath = Join-Path $OutDir 'app.ico'
if ((Get-Item -LiteralPath $icoPath).Length -lt 5000) {
    throw 'app.ico 体积异常，帧数据可能没写入'
}
$probe = New-Object System.Drawing.Icon($icoPath)
Write-Host ('  校验 app.ico -> ' + $probe.Width + 'x' + $probe.Height)
$probe.Dispose()
foreach ($n in @('tray-normal.png', 'tray-muted.png', 'brand.png', 'icon-256.png')) {
    $p = Join-Path $OutDir $n
    if ((Get-Item -LiteralPath $p).Length -lt 200) { throw ('产物异常: ' + $n) }
}

Write-Host "图标已生成到 $OutDir"

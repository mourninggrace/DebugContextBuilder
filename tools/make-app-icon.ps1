#Requires -Version 7
# Generates src/DebugContextBuilder/Assets/app.ico - the tray + exe icon for Debug Context Builder.
# Design: dark rounded square (VS Code-ish #1E1E1E) with an accent-coloured border and white
# "{}" braces (the app's AccentColor #2D7DD2 from App.xaml). Multi-size (16-64 px) ICO with
# PNG-compressed entries (Vista+ format; WPF and WinForms both read them fine).
# Re-run this script to regenerate the icon; the .ico is committed, the script is kept for provenance.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = 16, 24, 32, 48, 64
$bg = [System.Drawing.Color]::FromArgb(255, 30, 30, 30)       # #1E1E1E
$accent = [System.Drawing.Color]::FromArgb(255, 45, 125, 210) # #2D7DD2
$white = [System.Drawing.Color]::White

$icoPath = Join-Path $PSScriptRoot '..\src\DebugContextBuilder\Assets\app.ico'
$icoPath = [System.IO.Path]::GetFullPath($icoPath)
New-Item -ItemType Directory -Path (Split-Path $icoPath) -Force | Out-Null

function New-IconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    # Rounded-rect background.
    $radius = [Math]::Max(2, [int]($size / 6))
    $d = $radius * 2
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $d, $d, 180, 90)
    $path.AddArc($size - $d, 0, $d, $d, 270, 90)
    $path.AddArc($size - $d, $size - $d, $d, $d, 0, 90)
    $path.AddArc(0, $size - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $bgBrush = New-Object System.Drawing.SolidBrush($bg)
    $g.FillPath($bgBrush, $path)

    # Accent border.
    $pen = New-Object System.Drawing.Pen($accent, [Math]::Max(1.0, $size / 24.0))
    $g.DrawPath($pen, $path)

    # White "{}" centred.
    $fontSize = [single]($size * 0.62)
    $font = New-Object System.Drawing.Font('Consolas', $fontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $fmt = New-Object System.Drawing.StringFormat
    $fmt.Alignment = [System.Drawing.StringAlignment]::Center
    $fmt.LineAlignment = [System.Drawing.StringAlignment]::Center
    $textBrush = New-Object System.Drawing.SolidBrush($white)
    $rect = New-Object System.Drawing.RectangleF(0, 0, $size, $size)
    $g.DrawString('{}', $font, $textBrush, $rect, $fmt)

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()
    $ms.Dispose()
    $g.Dispose(); $bmp.Dispose(); $font.Dispose(); $path.Dispose(); $pen.Dispose()
    $bgBrush.Dispose(); $textBrush.Dispose(); $fmt.Dispose()
    return ,$bytes
}

$pngs = @{}
foreach ($s in $sizes) { $pngs[$s] = New-IconPng $s }

# Assemble a multi-size ICO: ICONDIR header + one directory entry per size + PNG blobs.
$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ms)
$bw.Write([UInt16]0)          # reserved
$bw.Write([UInt16]1)          # type: 1 = icon
$bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($s in $sizes) {
    $png = $pngs[$s]
    $bw.Write([Byte]$s)       # width  (< 256 for all our sizes)
    $bw.Write([Byte]$s)       # height
    $bw.Write([Byte]0)        # colour count
    $bw.Write([Byte]0)        # reserved
    $bw.Write([UInt16]1)      # planes
    $bw.Write([UInt16]32)     # bits per pixel
    $bw.Write([UInt32]$png.Length)
    $bw.Write([UInt32]$offset)
    $offset += $png.Length
}
foreach ($s in $sizes) { $bw.Write($pngs[$s]) }
$bw.Flush()
[System.IO.File]::WriteAllBytes($icoPath, $ms.ToArray())
$ms.Dispose()

# Verify it reads back as a valid icon.
$ico = New-Object System.Drawing.Icon($icoPath)
$len = (Get-Item $icoPath).Length
Write-Host "OK: wrote $icoPath ($len bytes, first frame $($ico.Width)x$($ico.Height))"
$ico.Dispose()
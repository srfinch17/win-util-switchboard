# Draws the app icon and writes src\WinUtilSwitchboard\app.ico. Run it again only to change the picture:
#   pwsh -File tools\make-icon.ps1
# Every size is drawn from lines at its own size (not shrunk from a big one), so the small ones stay sharp.
# -Preview <file.png> also saves one sheet with every size, the small ones enlarged, on a dark and a light strip.
param([string]$Preview)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

# A left-to-right sweep from one colour to the other that holds each colour pure over the outer quarters.
function New-Sweep($rect, $from, $to) {
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, $from, $to, 0.0
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend 4
    $blend.Colors = $from, $from, $to, $to; $blend.Positions = 0.0, 0.3, 0.7, 1.0
    $brush.InterpolationColors = $blend
    return $brush
}

function New-Picture([int]$n) {
    $bmp = New-Object System.Drawing.Bitmap $n, $n, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $u = $n / 64.0   # the picture is designed on a 64 by 64 grid
    $small = $n -le 24

    # the box: a dark rounded tile with a lit top edge
    $pad = if ($small) { 0.5 } else { 2 * $u }; $side = $n - 2 * $pad; $d = 2 * 13 * $u
    $tile = New-Object System.Drawing.Drawing2D.GraphicsPath
    $tile.AddArc($pad, $pad, $d, $d, 180, 90); $tile.AddArc($pad + $side - $d, $pad, $d, $d, 270, 90)
    $tile.AddArc($pad + $side - $d, $pad + $side - $d, $d, $d, 0, 90); $tile.AddArc($pad, $pad + $side - $d, $d, $d, 90, 90); $tile.CloseFigure()
    $all = New-Object System.Drawing.RectangleF 0, 0, $n, $n
    $wash = New-Object System.Drawing.Drawing2D.LinearGradientBrush $all, ([System.Drawing.Color]::FromArgb(0x2E, 0x33, 0x40)), ([System.Drawing.Color]::FromArgb(0x10, 0x12, 0x18)), 90.0
    $g.FillPath($wash, $tile)
    $edge = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(0x5A, 0x61, 0x70)), ([Math]::Max(1, 1.5 * $u))
    $g.DrawPath($edge, $tile)

    # two jacks and the cable that droops between them, blue where the voice goes in, orange where it comes out
    # (one jack sits lower than the other: side by side at one height, the two of them and the cable made a face)
    $ax = 16 * $u; $ay = 17 * $u; $bx = 48 * $u; $by = 33 * $u
    $cable = New-Object System.Drawing.Drawing2D.GraphicsPath
    $cable.AddBezier($ax, $ay, $ax - 1 * $u, 58 * $u, $bx - 14 * $u, 66 * $u, $bx, $by)
    $blue = [System.Drawing.Color]::FromArgb(0x56, 0xCC, 0xF2); $orange = [System.Drawing.Color]::FromArgb(0xF2, 0x99, 0x4A)
    $span = New-Object System.Drawing.RectangleF ($ax - 14 * $u), 0, ($bx - $ax + 28 * $u), $n   # wider than the cable: past its ends the colours would start over
    $thick = if ($small) { 9 * $u } else { 6.5 * $u }
    if (-not $small) {
        foreach ($halo in @(@(18, 12), @(15, 14), @(12, 18), @(9.5, 24))) {
            $soft = New-Sweep $span ([System.Drawing.Color]::FromArgb($halo[1], $blue)) ([System.Drawing.Color]::FromArgb($halo[1], $orange))
            $pen = New-Object System.Drawing.Pen $soft, ($halo[0] * $u); $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
            $g.DrawPath($pen, $cable); $pen.Dispose(); $soft.Dispose()
        }
    }
    $paint = New-Sweep $span $blue $orange
    $pen = New-Object System.Drawing.Pen $paint, $thick; $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $g.DrawPath($pen, $cable)
    if (-not $small) {
        $shine = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(150, 255, 255, 255)), (1.6 * $u); $shine.StartCap = 'Round'; $shine.EndCap = 'Round'
        $g.DrawPath($shine, $cable)
    }
    $ringR = if ($small) { 8.5 * $u } else { 7.5 * $u }; $holeR = 3.6 * $u
    foreach ($jack in @(@($ax, $ay), @($bx, $by))) {
        $ring = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0xE4, 0xE8, 0xF0))
        $g.FillEllipse($ring, $jack[0] - $ringR, $jack[1] - $ringR, 2 * $ringR, 2 * $ringR)
        if (-not $small) {
            $hole = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0x10, 0x12, 0x18))
            $g.FillEllipse($hole, $jack[0] - $holeR, $jack[1] - $holeR, 2 * $holeR, 2 * $holeR)
        }
    }
    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$pngs = foreach ($n in $sizes) {
    $bmp = New-Picture $n
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    , $ms.ToArray()
}

# An .ico file: a 6 byte header, one 16 byte entry per picture, then the pictures (each a whole PNG file).
$out = Join-Path $PSScriptRoot '..\src\WinUtilSwitchboard\app.ico'
$file = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $file
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $w.Write([byte]($sizes[$i] % 256)); $w.Write([byte]($sizes[$i] % 256)); $w.Write([byte]0); $w.Write([byte]0)   # 256 is written as 0
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
[System.IO.File]::WriteAllBytes($out, $file.ToArray())
"Wrote $((Resolve-Path $out).Path): $($sizes -join ', ') pixels, $($file.Length) bytes."

if ($Preview) {
    $sheet = New-Object System.Drawing.Bitmap 1000, 560
    $g = [System.Drawing.Graphics]::FromImage($sheet)
    $g.InterpolationMode = 'NearestNeighbor'; $g.PixelOffsetMode = 'Half'
    $g.Clear([System.Drawing.Color]::FromArgb(0x20, 0x22, 0x28)); $g.FillRectangle([System.Drawing.Brushes]::WhiteSmoke, 0, 280, 1000, 280)
    foreach ($y in 0, 280) {
        $big = New-Picture 256; $g.DrawImage($big, 12, $y + 12, 256, 256)
        $x = 290
        foreach ($n in 16, 24, 32, 48) { $p = New-Picture $n; $g.DrawImage($p, $x, $y + 12, $n * 3, $n * 3); $g.DrawImage($p, $x, $y + 180, $n, $n); $x += $n * 3 + 24 }
    }
    $g.Dispose(); $sheet.Save($Preview); "Preview: $Preview"
}

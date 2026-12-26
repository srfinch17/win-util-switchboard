# Draws the app icon and writes src\WinUtilSwitchboard\app.ico. Run it again only to change the picture:
#   pwsh -File tools\make-icon.ps1
# Every size is drawn from lines at its own size (not shrunk from a big one), so the small ones stay sharp.
# -Preview <file.png> also saves one sheet with every size, the small ones enlarged, on a dark and a light strip.
param([string]$Preview)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-Round($x, $y, $w, $h, $r) {
    $d = 2 * $r; $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90); $p.CloseFigure()
    return $p
}

function New-Picture([int]$n) {
    $bmp = New-Object System.Drawing.Bitmap $n, $n, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $u = $n / 64.0   # the picture is designed on a 64 by 64 grid
    $small = $n -le 24
    $rgb = { param($hex) [System.Drawing.Color]::FromArgb(($hex -shr 16) -band 255, ($hex -shr 8) -band 255, $hex -band 255) }

    # the case: a dark rounded tile, a little purple at the top like a stage at night
    $pad = if ($small) { 0.5 } else { 2 * $u }; $side = $n - 2 * $pad
    $tile = New-Round $pad $pad $side $side (13 * $u)
    $all = New-Object System.Drawing.RectangleF 0, 0, $n, $n
    $wash = New-Object System.Drawing.Drawing2D.LinearGradientBrush $all, (& $rgb 0x3A2F5C), (& $rgb 0x0E1018), 90.0
    $g.FillPath($wash, $tile)
    $edge = New-Object System.Drawing.Pen (& $rgb 0x6A6390), ([Math]::Max(1, 1.5 * $u))
    $g.DrawPath($edge, $tile)

    # four pads, the four colours a sound can have on the board. The orange one is being played: it glows.
    $box = if ($small) { 23 * $u } else { 21 * $u }; $gap = if ($small) { 4 * $u } else { 5 * $u }
    $x0 = ($n - 2 * $box - $gap) / 2; $corner = if ($small) { 3 * $u } else { 5.5 * $u }
    $pads = @(@(0, 0, 0x56CCF2, $false), @(1, 0, 0xB388F5, $false), @(0, 1, 0x6FCF97, $false), @(1, 1, 0xFFA23E, $true))
    $g.SetClip($tile)   # the glow stays inside the case
    foreach ($p in $pads) {
        $x = $x0 + $p[0] * ($box + $gap); $y = $x0 + $p[1] * ($box + $gap); $c = & $rgb $p[2]
        if ($p[3] -and -not $small) {
            foreach ($halo in @(@(9, 16), @(6, 26), @(3.5, 42))) {
                $soft = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb($halo[1], $c))
                $grow = $halo[0] * $u; $shape = New-Round ($x - $grow) ($y - $grow) ($box + 2 * $grow) ($box + 2 * $grow) ($corner + $grow)
                $g.FillPath($soft, $shape); $soft.Dispose(); $shape.Dispose()
            }
        }
        $shape = New-Round $x $y $box $box $corner
        $r = New-Object System.Drawing.RectangleF $x, ($y - 1), $box, ($box + 2)
        $dim = if ($p[3]) { 1.0 } else { 0.72 }   # the three at rest are a little darker, so the played one wins
        $top = [System.Drawing.Color]::FromArgb([int]($c.R * $dim), [int]($c.G * $dim), [int]($c.B * $dim))
        $low = [System.Drawing.Color]::FromArgb([int]($c.R * $dim * 0.62), [int]($c.G * $dim * 0.62), [int]($c.B * $dim * 0.62))
        $fill = New-Object System.Drawing.Drawing2D.LinearGradientBrush $r, $top, $low, 90.0
        $g.FillPath($fill, $shape); $fill.Dispose()
        if (-not $small) {
            # a line of light along the top of each pad: rubber catching the lamp
            $shine = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb($(if ($p[3]) { 190 } else { 90 }), 255, 255, 255)), (1.6 * $u)
            $shine.StartCap = 'Round'; $shine.EndCap = 'Round'
            $g.DrawLine($shine, $x + $corner, $y + 2.6 * $u, $x + $box - $corner, $y + 2.6 * $u); $shine.Dispose()
        }
        $shape.Dispose()
    }

    $g.ResetClip()
    if ($n -ge 32) {
        # the sound leaving the played pad: three bars of a wave, cut out of it in the dark of the case
        $x = $x0 + $box + $gap; $y = $x0 + $box + $gap; $ink = New-Object System.Drawing.Pen (& $rgb 0x2A1606), (2.8 * $u)
        $ink.StartCap = 'Round'; $ink.EndCap = 'Round'; $mid = $y + $box / 2 + 0.8 * $u
        foreach ($bar in @(@(0.27, 3.2), @(0.5, 6.2), @(0.73, 4.2))) {
            $bx = $x + $box * $bar[0]; $g.DrawLine($ink, $bx, $mid - $bar[1] * $u, $bx, $mid + $bar[1] * $u)
        }
        $ink.Dispose()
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

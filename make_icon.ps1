Add-Type -AssemblyName System.Drawing

function Draw-GameMate {
    param([System.Drawing.Graphics]$g, [int]$s)

    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $x = [float]($s * 0.035); $y = [float]($s * 0.035)
    $w = [float]($s * 0.93);  $h = [float]($s * 0.93)
    $rad = [float]($s * 0.21)
    $d = $rad * 2
    $bgPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $bgPath.AddArc($x, $y, $d, $d, 180, 90)
    $bgPath.AddArc(($x + $w - $d), $y, $d, $d, 270, 90)
    $bgPath.AddArc(($x + $w - $d), ($y + $h - $d), $d, $d, 0, 90)
    $bgPath.AddArc($x, ($y + $h - $d), $d, $d, 90, 90)
    $bgPath.CloseFigure()

    $bgRect = New-Object System.Drawing.RectangleF $x, $y, $w, $h
    $c1 = [System.Drawing.Color]::FromArgb(255, 46, 54, 72)
    $c2 = [System.Drawing.Color]::FromArgb(255, 17, 21, 29)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush $bgRect, $c1, $c2, 90.0
    $g.FillPath($grad, $bgPath)

    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 240, 244, 250))
    $cy = [float]($s * 0.56)
    $r1 = [float]($s * 0.155)
    $lx = [float]($s * 0.185)
    $rx = [float]($s * 0.815)
    $g.FillEllipse($white, ($lx - $r1), ($cy - $r1), ($r1 * 2), ($r1 * 2))
    $g.FillEllipse($white, ($rx - $r1), ($cy - $r1), ($r1 * 2), ($r1 * 2))
    $g.FillRectangle($white, $lx, ($cy - [float]($s * 0.125)), ([float]($s * 0.63)), ([float]($s * 0.25)))

    $dark = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 24, 29, 39))
    $dx = [float]($s * 0.305); $dy = $cy
    $arm = [float]($s * 0.080); $th = [float]($s * 0.028)
    if ($s -le 24) { $arm = [float]($s * 0.105); $th = [float]($s * 0.040) }
    $g.FillRectangle($dark, ($dx - $arm), ($dy - $th), ($arm * 2), ($th * 2))
    $g.FillRectangle($dark, ($dx - $th), ($dy - $arm), ($th * 2), ($arm * 2))

    if ($s -gt 24) {
        $br = [float]($s * 0.028)
        $b1x = [float]($s * 0.675); $b1y = [float]($cy - [float]($s * 0.055))
        $b2x = [float]($s * 0.750); $b2y = [float]($cy + [float]($s * 0.045))
        $g.FillEllipse($dark, ($b1x - $br), ($b1y - $br), ($br * 2), ($br * 2))
        $g.FillEllipse($dark, ($b2x - $br), ($b2y - $br), ($br * 2), ($br * 2))
    }

    $penW = [float]([math]::Max(1.2, $s * 0.028))
    $cyan = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 76, 194, 255)), $penW
    $cyan.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $cyan.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $wx = [float]($s * 0.80); $wy = [float]($s * 0.28)
    $r2 = [float]($s * 0.105)
    $r3 = [float]($s * 0.175)
    $g.DrawArc($cyan, ($wx - $r2), ($wy - $r2), ($r2 * 2), ($r2 * 2), -50, 100)
    if ($s -gt 24) {
        $g.DrawArc($cyan, ($wx - $r3), ($wy - $r3), ($r3 * 2), ($r3 * 2), -50, 100)
    }

    $bgPath.Dispose(); $grad.Dispose(); $white.Dispose(); $dark.Dispose(); $cyan.Dispose()
}

$out = Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'GameMate.ico'
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$pngs = New-Object System.Collections.ArrayList

foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    Draw-GameMate -g $g -s $s
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    [void]$pngs.Add($ms.ToArray())
    $bmp.Dispose(); $ms.Dispose()
}

$fs = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $data = $pngs[$i]
    $bw.Write([byte]$dim); $bw.Write([byte]$dim)
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$data.Length); $bw.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($d in $pngs) { $bw.Write($d) }
$bw.Flush()
[IO.File]::WriteAllBytes($out, $fs.ToArray())
$bw.Dispose(); $fs.Dispose()

Write-Output ("ico: " + $out + "  " + (Get-Item $out).Length + " bytes, sizes=" + ($sizes -join ','))

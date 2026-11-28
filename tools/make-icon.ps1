# Draws src\hallow.ico (the app / tray icon): a teal capture frame on the Hallow dark tile. Run once; the .ico is committed.
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$pngs = foreach ($s in $sizes) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $r = [single]($s * 0.22); $p = New-Object Drawing.Drawing2D.GraphicsPath
    $w = [single]($s - 1)
    $p.AddArc(0, 0, 2 * $r, 2 * $r, 180, 90); $p.AddArc($w - 2 * $r, 0, 2 * $r, 2 * $r, 270, 90); $p.AddArc($w - 2 * $r, $w - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc(0, $w - 2 * $r, 2 * $r, 2 * $r, 90, 90); $p.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A))), $p)
    $teal = [Drawing.Color]::FromArgb(0x2E, 0xC4, 0xB6)
    $pen = New-Object Drawing.Pen $teal, ([single][Math]::Max(1.6, $s * 0.09)); $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $a = [single]($s * 0.22); $z = [single]($s * 0.78); $l = [single]($s * 0.2)
    foreach ($c in @(@($a, $a, 1, 1), @($z, $a, -1, 1), @($a, $z, 1, -1), @($z, $z, -1, -1))) {
        $g.DrawLine($pen, $c[0], $c[1], $c[0] + $c[2] * $l, $c[1]); $g.DrawLine($pen, $c[0], $c[1], $c[0], $c[1] + $c[3] * $l)
    }
    $d = [single]($s * 0.2); $g.FillEllipse((New-Object Drawing.SolidBrush $teal), [single]($s / 2 - $d / 2), [single]($s / 2 - $d / 2), $d, $d)
    $g.Dispose(); $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); , $ms.ToArray()
}
$out = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$off); $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '..\src\hallow.ico'), $out.ToArray())
"Wrote src\hallow.ico"

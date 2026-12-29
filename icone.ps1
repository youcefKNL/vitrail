# Dessine icone.png (1024 px) : un vitrail aux verres colorés sertis de blanc.
Add-Type -AssemblyName System.Drawing
$b = New-Object Drawing.Bitmap 1024, 1024
$g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
$f = New-Object Drawing.Drawing2D.GraphicsPath
$x = 92; $w = 840; $r = 380
$f.AddArc($x, $x, $r, $r, 180, 90); $f.AddArc($x + $w - $r, $x, $r, $r, 270, 90)
$f.AddArc($x + $w - $r, $x + $w - $r, $r, $r, 0, 90); $f.AddArc($x, $x + $w - $r, $r, $r, 90, 90); $f.CloseFigure()
$g.SetClip($f)
function Verre($c, $p) {
  $pts = [Drawing.PointF[]]@(for ($i = 0; $i -lt $p.Count; $i += 2) { New-Object Drawing.PointF $p[$i], $p[$i + 1] })
  $g.FillPolygon((New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml($c))), $pts)
  $g.DrawPolygon($plomb, $pts)
}
$plomb = New-Object Drawing.Pen ([Drawing.Color]::White), 26; $plomb.LineJoin = 'Round'
Verre '#0A84FF' @(0,0, 600,0, 430,400, 0,560)
Verre '#FF9F0A' @(600,0, 1024,0, 1024,430, 430,400)
Verre '#FF375F' @(1024,430, 1024,1024, 640,1024, 430,400)
Verre '#5E5CE6' @(0,560, 430,400, 640,1024, 0,1024)
$g.Dispose(); $b.Save("$PSScriptRoot\icone.png")

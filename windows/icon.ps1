Add-Type -AssemblyName System.Drawing
$bitmap = New-Object System.Drawing.Bitmap(64,64)
$g = [System.Drawing.Graphics]::FromImage($bitmap)
$g.SmoothingMode='AntiAlias'
$g.FillEllipse([System.Drawing.Brushes]::Black,0,0,64,64)
$brush=[System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#C6A1FF'))
for ($i=0; $i -lt 3; $i++) {
    $x=10+14*$i
    $y=15+6*$i
    $d=10-2*$i
    $p=[System.Drawing.Point[]]@([System.Drawing.Point]::new($x,46),[System.Drawing.Point]::new(($x+$d),$y),[System.Drawing.Point]::new(($x+$d+9),$y),[System.Drawing.Point]::new(($x+9),46))
    $g.FillPolygon($brush,$p)
}
$icon=[System.Drawing.Icon]::FromHandle($bitmap.GetHicon())
$stream=[IO.File]::Create("$PSScriptRoot\Luma.ico")
try { $icon.Save($stream) }
finally { $stream.Dispose(); $g.Dispose(); $bitmap.Dispose(); $icon.Dispose(); $brush.Dispose() }
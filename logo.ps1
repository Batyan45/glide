Add-Type -AssemblyName System.Drawing
$ErrorActionPreference="Stop"
$icon=[IO.BinaryWriter]::new([IO.File]::Create([IO.Path]::Combine($PSScriptRoot,"src","Glide.ico")))
try {
    [int[]]$sizes=16,24,32,48,64,128,256
    $icon.Write([int16]0);$icon.Write([int16]1);$icon.Write([int16]$sizes.Length)
    $pos=6+16*$sizes.Length
    $images=[Collections.Generic.List[byte[]]]::new()
    foreach ($size in $sizes) {
        $bitmap=[Drawing.Bitmap]::new($size,$size)
        $g=[Drawing.Graphics]::FromImage($bitmap)
        $g.SmoothingMode="AntiAlias"
        $g.ScaleTransform($size/256.0,$size/256.0)
        $g.Clear([Drawing.Color]::Transparent)
        $arc=[Drawing.Drawing2D.GraphicsPath]::new()
        $arc.AddArc(8,8,110,110,180,90);$arc.AddArc(138,8,110,110,270,90)
        $arc.AddArc(138,138,110,110,0,90);$arc.AddArc(8,138,110,110,90,90)
        $arc.CloseFigure()
        $brush=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0,0),[Drawing.Point]::new(220,240),[Drawing.Color]::FromArgb(55,72,83),[Drawing.Color]::FromArgb(18,24,32))
        $g.FillPath($brush,$arc)
        $pen=[Drawing.Pen]::new([Drawing.Color]::FromArgb(115,233,202),27)
        $pen.StartCap='Round';$pen.EndCap='Round'
        $g.DrawLine($pen,58,155,88,85)
        $g.DrawLine($pen,101,183,152,63)
        $pen.Color=[Drawing.Color]::FromArgb(255,204,125)
        $g.DrawLine($pen,162,170,193,98)
        $g.Dispose();$brush.Dispose();$arc.Dispose();$pen.Dispose()
        $stream=[IO.MemoryStream]::new()
        $bitmap.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
        $bitmap.Dispose()
        $data=$stream.ToArray()
        $stream.Dispose()
        $images.Add($data)
        $icon.Write([byte]($size%256));$icon.Write([byte]($size%256))
        $icon.Write([int16]0);$icon.Write([int16]1);$icon.Write([int16]32)
        $icon.Write([int32]$data.Length);$icon.Write([int32]$pos)
        $pos+=$data.Length
    }
    foreach($data in $images) { $icon.Write($data) }
} finally { $icon.Dispose() }

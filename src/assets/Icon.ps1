Add-Type -AssemblyName System.Drawing
$ico=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\JuYin.ico"))
$sizes=@(16,24,32,48,64,128,256)
$ico.Write([uint16]0)
$ico.Write([uint16]1)
$ico.Write([uint16]$sizes.Length)
$offset=6+16*$sizes.Length
$list=@()
foreach($n in $sizes) {
    $bmp=[Drawing.Bitmap]::new($n,$n)
    $g=[Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode="AntiAlias"
    $g.ScaleTransform($n/34,$n/34)
    $g.FillEllipse([Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml("#F26536")),0,0,34,34)
    $pen=[Drawing.Pen]::new([Drawing.Color]::White,2.8)
    $pen.StartCap=$pen.EndCap="Round"
    $g.DrawLine($pen,7,15,7,20)
    $g.DrawLine($pen,12,11,12,24)
    $g.DrawLine($pen,17,7,17,26)
    $g.DrawLine($pen,22,11,22,22)
    $g.DrawLine($pen,27,15,27,18)
    $s=[IO.MemoryStream]::new()
    $bmp.Save($s,[Drawing.Imaging.ImageFormat]::Png)
    $list+=,($s.ToArray())
    $ico.Write([byte]($n%256));$ico.Write([byte]($n%256))
    $ico.Write([uint16]0);$ico.Write([uint16]1);$ico.Write([uint16]32)
    $ico.Write([int]$s.Length);$ico.Write([int]$offset)
    $offset+=$s.Length
    $g.Dispose();$bmp.Dispose();$s.Dispose()
}
foreach($bytes in $list){$ico.Write([byte[]]$bytes)}
$ico.Close()

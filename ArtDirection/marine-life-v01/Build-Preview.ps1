$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\nonplayer-pixel-v01\Pack-GeneratedAtlases.ps1" -LibraryOnly
$overview=New-Object Drawing.Bitmap(1200,445)
$g=[Drawing.Graphics]::FromImage($overview)
$g.Clear([Drawing.ColorTranslator]::FromHtml('#071D2A'))
$g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$g.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::Half
$title=New-Object Drawing.Font('Consolas',22,[Drawing.FontStyle]::Bold)
$label=New-Object Drawing.Font('Consolas',18,[Drawing.FontStyle]::Bold)
$small=New-Object Drawing.Font('Consolas',12)
$ink=New-Object Drawing.SolidBrush([Drawing.ColorTranslator]::FromHtml('#E6F5E8'))
$muted=New-Object Drawing.SolidBrush([Drawing.ColorTranslator]::FromHtml('#8FBEBC'))
$card=New-Object Drawing.SolidBrush([Drawing.ColorTranslator]::FromHtml('#133947'))
$g.DrawString('EDIBLE MARINE LIFE / PIXEL EXPANSION',$title,$ink,28,20)
$g.DrawString('3 species  /  24 animation frames  /  6 creatures added',$small,$muted,30,61)
$names=@('Shrimp','Hermit-Crab','Scallop')
for($i=0;$i -lt 3;$i++){
  $x=30+$i*390
  $g.FillRectangle($card,$x,101,360,315)
  $p=New-Object PixelBuffer("$PSScriptRoot\atlases\$($names[$i]).png")
  $r=New-Object Drawing.Rectangle(0,0,256,256)
  if($i -eq 2){$r.X=512}
  $b=$p.Bounds($r,128)
  $s=[Math]::Min(300.0/$b.Width,204.0/$b.Height)
  $dw=[int]($b.Width*$s);$dh=[int]($b.Height*$s)
  $d=New-Object Drawing.Rectangle([int]($x+(360-$dw)/2),[int](119+(211-$dh)/2),$dw,$dh)
  $g.DrawImage($p.Image,$d,$b,[Drawing.GraphicsUnit]::Pixel)
  $g.DrawString($names[$i].ToUpper(),$label,$ink,[single]($x+18),[single]346)
  $g.DrawString('8 frames / edible',$small,$muted,[single]($x+18),[single]380)
  $p.Dispose()
}
$overview.Save("$PSScriptRoot\preview.png",[Drawing.Imaging.ImageFormat]::Png)
$g.Dispose();$overview.Dispose();$title.Dispose();$label.Dispose();$small.Dispose();$ink.Dispose();$muted.Dispose();$card.Dispose()

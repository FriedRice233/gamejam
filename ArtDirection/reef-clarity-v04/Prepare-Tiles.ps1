$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$projectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$source=[Drawing.Bitmap]::new((Join-Path $projectRoot 'Assets/Textures/ReferenceReef/Underwater Ruins Reference.jpg'))
$tilesPath=Join-Path $PSScriptRoot 'tiles'
New-Item -ItemType Directory -Path $tilesPath -Force | Out-Null
$records=@()
for($row=0;$row -lt 3;$row++){
 for($col=0;$col -lt 3;$col++){
  $left=[int][Math]::Floor($source.Width*$col/3.0)
  $right=[int][Math]::Floor($source.Width*($col+1)/3.0)
  $top=[int][Math]::Floor($source.Height*$row/3.0)
  $bottom=[int][Math]::Floor($source.Height*($row+1)/3.0)
  $x=[Math]::Max(0,$left-40);$y=[Math]::Max(0,$top-40)
  $w=[Math]::Min($source.Width,$right+40)-$x
  $h=[Math]::Min($source.Height,$bottom+40)-$y
  $id="r$row-c$col"
  $tile=$source.Clone([Drawing.Rectangle]::new($x,$y,$w,$h),[Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $tile.Save((Join-Path $tilesPath ($id+'-source.png')),[Drawing.Imaging.ImageFormat]::Png)
  $tile.Dispose()
  $records+=[pscustomobject]@{id=$id;x=$x;y=$y;width=$w;height=$h;coreLeft=$left;coreTop=$top;coreRight=$right;coreBottom=$bottom}
 }
}
@{sourceWidth=$source.Width;sourceHeight=$source.Height;outputScale=3;overlap=40;tiles=$records} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'tiles.json') -Encoding utf8
$source.Dispose()
$records | Format-Table id,x,y,width,height

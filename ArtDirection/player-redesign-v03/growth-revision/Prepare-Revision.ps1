$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$projectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$assetDirectory=Join-Path $projectRoot 'Assets/Graphics/Player/RegrowthHeroV3'
$rigPath=Join-Path $PSScriptRoot 'form-rigs.json'
$manifestPath=Join-Path $PSScriptRoot '../production/manifest.json'
foreach($relativePath in @('balanced-5-7.png','equal-eight.png','form-rigs.json','../production/manifest.json')){
 $requiredPath=Join-Path $PSScriptRoot $relativePath
 if(-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)){
  throw "Required player art revision source is missing: $requiredPath. No sprites have been exported."
 }
}
$rigs=Get-Content -LiteralPath $rigPath -Raw | ConvertFrom-Json
$manifest=Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
function Measure-Head([Drawing.Bitmap]$b,[Drawing.Rectangle]$r){
 $l=$r.Right;$t=$r.Bottom;$rr=-1;$bb=-1
 for($y=$r.Top;$y -lt $r.Bottom;$y+=2){for($x=$r.Left;$x -lt $r.Right;$x++){
 if($b.GetPixel($x,$y).A -ge 200){$l=[Math]::Min($l,$x);$t=[Math]::Min($t,$y);$rr=[Math]::Max($rr,$x);$bb=[Math]::Max($bb,$y)}
 }}
 if($rr -lt $l){throw "Empty head $r"}
 [Drawing.Rectangle]::new($l,$t,$rr-$l+1,$bb-$t+1)
}
function Export-Registered([Drawing.Bitmap]$src,[Drawing.Rectangle]$cell,[Drawing.Rectangle]$head,[string]$path){
 $scale=82.0/$head.Width
 $out=[Drawing.Bitmap]::new(192,160,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
 for($y=0;$y -lt 160;$y++){for($x=0;$x -lt 192;$x++){
 $sx=[int][Math]::Floor($head.X+$head.Width/2.0+($x+.5-96)/$scale)
 $sy=[int][Math]::Floor($head.Y+($y+.5-16)/$scale)
 if($cell.Contains($sx,$sy)){$out.SetPixel($x,$y,$src.GetPixel($sx,$sy))}
 }}
 $out.Save($path,[Drawing.Imaging.ImageFormat]::Png);$out.Dispose()
}
$odd=[Drawing.Bitmap]::new((Join-Path $PSScriptRoot 'balanced-5-7.png'))
$info=[Collections.Generic.List[object]]::new()
foreach($i in @(0,1)){
 $roi=if($i -eq 0){[Drawing.Rectangle]::new(365,40,490,250)}else{[Drawing.Rectangle]::new(1290,40,520,250)}
 $head=Measure-Head $odd $roi
 $name=if($i -eq 0){'body-5'}else{'body-7'}
 Export-Registered $odd ([Drawing.Rectangle]::new($i*1086,0,1086,724)) $head (Join-Path $assetDirectory ($name+'.png'))
 $info.Add(@{name=$name;head=$head;scale=82.0/$head.Width})
}
$odd.Dispose()
$eight=[Drawing.Bitmap]::new((Join-Path $PSScriptRoot 'equal-eight.png'))
$head=Measure-Head $eight ([Drawing.Rectangle]::new(450,40,630,310))
Export-Registered $eight ([Drawing.Rectangle]::new(0,0,1536,1024)) $head (Join-Path $assetDirectory 'body-8.png')
$info.Add(@{name='body-8';head=$head;scale=82.0/$head.Width})
$eight.Dispose()
$info | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'registration.json') -Encoding utf8
# Authored roots and tips are required alongside the registered sprites.
$manifest | Add-Member -NotePropertyName formRigs -NotePropertyValue @($rigs) -Force
$manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $manifestPath -Encoding utf8
$info | ForEach-Object{$_|ConvertTo-Json -Depth 4 -Compress}

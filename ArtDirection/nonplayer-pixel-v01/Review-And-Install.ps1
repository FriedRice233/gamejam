param([switch]$Install)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\Pack-GeneratedAtlases.ps1"
$root='D:\gamejam-main'
$inventory=Get-Content -LiteralPath "$PSScriptRoot\original-inventory.json" -Raw | ConvertFrom-Json
$reports=Get-Content -LiteralPath "$PSScriptRoot\packing-report.json" -Raw | ConvertFrom-Json
$manifest=@()
$overview=New-Object Drawing.Bitmap(1200,1020)
$g=[Drawing.Graphics]::FromImage($overview)
$g.Clear([Drawing.ColorTranslator]::FromHtml('#071D2A'))
$g.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$g.PixelOffsetMode=[Drawing.Drawing2D.PixelOffsetMode]::Half
$font=New-Object Drawing.Font('Consolas',20,[Drawing.FontStyle]::Bold)
$small=New-Object Drawing.Font('Consolas',12)
$ink=New-Object Drawing.SolidBrush([Drawing.ColorTranslator]::FromHtml('#E6F5E8'))
$muted=New-Object Drawing.SolidBrush([Drawing.ColorTranslator]::FromHtml('#8FBEBC'))
$card=New-Object Drawing.SolidBrush([Drawing.ColorTranslator]::FromHtml('#133947'))
$g.DrawString('NPC PIXEL REWORK / 9 SPECIES',$font,$ink,28,22)
$g.DrawString('Pakora -> Crab    |    Melvin unchanged',$small,$muted,30,60)
for($i=0;$i -lt $config.Count;$i++){
  $c=$config[$i]
  $path='Assets\Graphics\'+$c.Suffix
  $original=$inventory | Where-Object Path -eq $path
  $runtime=Join-Path $root $path
  $m=$mapping | Where-Object Path -eq $path
  $atlas=Join-Path "$PSScriptRoot\atlases" ($c.Name+'.png')
  if(-not(Test-Path -LiteralPath $atlas)){throw "Missing atlas: $atlas"}
  if((Get-FileHash -LiteralPath "$runtime.meta").Hash -ne $original.MetaSHA256){throw "Metadata changed: $path"}
  if((Get-FileHash -LiteralPath (Join-Path "$PSScriptRoot\originals" $path)).Hash -ne $original.SHA256){throw "Backup mismatch: $path"}
  $p=New-Object PixelBuffer($atlas)
  if($p.W -ne $m.Width -or $p.H -ne $m.Height){throw "Wrong atlas dimensions: $path"}
  $inside=0L;$total=0L
  for($a=3;$a -lt $p.Data.Length;$a+=4){if($p.Data[$a] -gt 0){$total++}}
  foreach($f in $m.Frames){
    $rect=New-Object Drawing.Rectangle($f.X,$f.Y,$f.Width,$f.Height)
    $bounds=$p.Bounds($rect,16)
    if($bounds.IsEmpty){throw "Empty frame $($f.Name)"}
    if($bounds.Left -le $rect.Left -or $bounds.Top -le $rect.Top -or $bounds.Right -ge $rect.Right -or $bounds.Bottom -ge $rect.Bottom){throw "No transparent padding: $($f.Name)"}
    for($y=$rect.Top;$y -lt $rect.Bottom;$y++){for($x=$rect.Left;$x -lt $rect.Right;$x++){if($p.Data[($y*$p.W+$x)*4+3] -gt 0){$inside++}}}
  }
  if($inside -ne $total){throw "Pixels outside slices or overlapping slices: $path ($inside/$total)"}
  $newHash=(Get-FileHash -LiteralPath $atlas).Hash
  $currentHash=(Get-FileHash -LiteralPath $runtime).Hash
  if($currentHash -ne $original.SHA256 -and $currentHash -ne $newHash){throw "Runtime image changed since backup: $path"}
  $manifest += [pscustomobject]@{Path=$path;Name=$c.Name;Frames=$m.Frames.Count;Width=$m.Width;Height=$m.Height;OriginalSHA256=$original.SHA256;InstalledSHA256=$newHash;MetaSHA256=$original.MetaSHA256;Source="generated\$($c.Name).png";Atlas="atlases\$($c.Name).png";TransparentPadding=$true;PixelsOutsideSlices=0}
  $cx=30+($i%3)*390;$cy=104+[Math]::Floor($i/3)*300
  $g.FillRectangle($card,$cx,$cy,360,274)
  $index=if($c.Name -eq '2.0'){3}else{0}
  $f=$m.Frames | Where-Object { $_.Name -match ('_'+$index+'$') } | Select-Object -First 1
  $b=$p.Bounds((New-Object Drawing.Rectangle($f.X,$f.Y,$f.Width,$f.Height)),16)
  $scale=[Math]::Min(290.0/$b.Width,184.0/$b.Height)
  $dw=[int]($b.Width*$scale);$dh=[int]($b.Height*$scale)
  $dest=New-Object Drawing.Rectangle([int]($cx+(360-$dw)/2),[int]($cy+14+(196-$dh)/2),$dw,$dh)
  $g.DrawImage($p.Image,$dest,$b,[Drawing.GraphicsUnit]::Pixel)
  $label=if($c.Name -eq 'Pakora-Crab'){'CRAB (was PAKORA)'}else{$c.Name.ToUpper()}
  $g.DrawString($label,$font,$ink,[single]($cx+18),[single]($cy+215))
  $g.DrawString("$($m.Frames.Count) frames",$small,$muted,[single]($cx+18),[single]($cy+246))
  $p.Dispose()
}
$overview.Save("$PSScriptRoot\preview.png",[Drawing.Imaging.ImageFormat]::Png)
$g.Dispose();$overview.Dispose();$font.Dispose();$small.Dispose();$ink.Dispose();$muted.Dispose();$card.Dispose()
if($manifest.Count -ne 9){throw 'Expected nine replacement atlases'}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$PSScriptRoot\replacement-manifest.json" -Encoding UTF8
if($Install){
  foreach($item in $manifest){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $item.Atlas) -Destination (Join-Path $root $item.Path)}
  Write-Host 'Installed nine PNG atlases; metadata untouched.'
}
[pscustomobject]@{Atlases=$manifest.Count;Frames=($manifest | Measure-Object Frames -Sum).Sum;AllSlicesHaveContent=$true;TransparentPadding=$true;PixelsOutsideSlices=0;Installed=[bool]$Install} | ConvertTo-Json

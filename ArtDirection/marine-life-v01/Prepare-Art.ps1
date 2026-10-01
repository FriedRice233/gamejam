$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\nonplayer-pixel-v01\Pack-GeneratedAtlases.ps1" -LibraryOnly
New-Item -ItemType Directory -Path "$PSScriptRoot\atlases" -Force | Out-Null
$reports=@()
foreach($name in @('Shrimp','Hermit-Crab','Scallop')) {
  $c=Get-Content -LiteralPath "$PSScriptRoot\components\$name.json" -Raw | ConvertFrom-Json
  $parts=@($c.parts | Sort-Object centerY)
  if($parts.Count -ne 8){throw "Expected 8 frames: $name"}
  $parts=@($parts[0..3] | Sort-Object centerX)+@($parts[4..7] | Sort-Object centerX)
  $sourceRects=@($parts | ForEach-Object {
    $x=[Math]::Max(0,$_.minX-2);$y=[Math]::Max(0,$_.minY-2)
    $right=[Math]::Min($c.width,$_.maxX+3);$bottom=[Math]::Min($c.height,$_.maxY+3)
    $x;$y;($right-$x);($bottom-$y)
  })
  $rects=@(0..7 | ForEach-Object {($_%4)*256;[int]([Math]::Floor($_/4)*256);256;256})
  $reports += [AtlasPacking]::Pack("$PSScriptRoot\generated\$name.png","$PSScriptRoot\atlases\$name.png",1024,512,4,2,(0..7),$rects,$sourceRects,0.82,0.82,$false)
}
$reports | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$PSScriptRoot\packing-report.json" -Encoding UTF8
$reports | Select-Object output,frames,width,height | ConvertTo-Json

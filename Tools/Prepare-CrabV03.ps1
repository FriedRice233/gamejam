$ErrorActionPreference = 'Stop'
$outputRoot = 'D:\gamejam-main\ArtDirection\selected-sprites-v03'
$components = Get-Content -LiteralPath "$outputRoot\Crab-components.json" -Raw | ConvertFrom-Json
if ($components.parts.Count -ne 30) { throw 'Expected exactly 30 complete crabs.' }
$partsByY = @($components.parts | Sort-Object centerY)
$ordered = @()
for ($row = 0; $row -lt 6; $row++) { $ordered += @($partsByY[($row*5)..($row*5+4)] | Sort-Object centerX) }
$frames = @()
for ($i = 0; $i -lt 30; $i++) {
    $p = $ordered[$i]
    $x = [Math]::Max(0, $p.minX - 3)
    $top = [Math]::Max(0, $p.minY - 3)
    $right = [Math]::Min($components.width, $p.maxX + 4)
    $bottom = [Math]::Min($components.height, $p.maxY + 4)
    $frames += @{name="Crab_$i"; x=$x; y=($components.height-$bottom); width=($right-$x); height=($bottom-$top); pivotX=(($p.centerX-$x)/($right-$x)); pivotY=(($bottom-$p.centerY)/($bottom-$top))}
}
$ppu = ($ordered | Measure-Object width -Average).Average / 1.9
$atlas = @{name='Crab'; source='ArtDirection/selected-sprites-v03/Crab.png'; destination='Assets/Graphics/Whole/Crab.png'; pixelsPerUnit=$ppu; frames=$frames}
@{atlases=@($atlas)} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath "$outputRoot\import-manifest.json" -Encoding UTF8
'Prepared 30 new crab frames with preserved sprite names.'

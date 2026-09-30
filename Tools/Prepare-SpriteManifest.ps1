$ErrorActionPreference = 'Stop'
$outputRoot = 'D:\gamejam-main\ArtDirection\selected-sprites-v02'
$inspection = Get-Content -LiteralPath "$outputRoot\atlas-inspection.json" -Raw | ConvertFrom-Json
$atlases = @()
foreach ($name in @('Melvin', 'Phillip', 'Crab')) {
    $components = Get-Content -LiteralPath "$outputRoot\$name-components.json" -Raw | ConvertFrom-Json
    $columns = if ($name -eq 'Melvin') { 6 } else { 5 }
    if ($components.parts.Count -ne $columns * 6) { throw "Unexpected frame count for $name" }
    $partsByY = @($components.parts | Sort-Object centerY)
    $ordered = @()
    for ($row = 0; $row -lt 6; $row++) {
        $ordered += @($partsByY[($row * $columns)..(($row + 1) * $columns - 1)] | Sort-Object centerX)
    }
    $oldWidth = if ($name -eq 'Melvin') { ($inspection[0].cells | Measure-Object width -Average).Average } elseif ($name -eq 'Phillip') { ($inspection[2].cells | Measure-Object width -Average).Average } else { 190 }
    $newWidth = ($ordered | Measure-Object width -Average).Average
    $prefix = if ($name -eq 'Melvin') { 'Melvin Orange' } else { $name }
    $frames = @()
    for ($i = 0; $i -lt $ordered.Count; $i++) {
        $part = $ordered[$i]
        $x = [Math]::Max(0, $part.minX - 4)
        $top = [Math]::Max(0, $part.minY - 4)
        $right = [Math]::Min($components.width, $part.maxX + 5)
        $bottom = [Math]::Min($components.height, $part.maxY + 5)
        $frames += @{name="${prefix}_$i"; x=$x; y=($components.height - $bottom); width=($right-$x); height=($bottom-$top); pivotX=(($part.centerX-$x)/($right-$x)); pivotY=(($bottom-$part.centerY)/($bottom-$top))}
    }
    $atlases += @{name=$name; source="ArtDirection/selected-sprites-v02/$name.png"; destination="Assets/Graphics/Whole/$prefix.png"; pixelsPerUnit=(100.0*$newWidth/$oldWidth); frames=$frames}
}
@{atlases=$atlases} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath "$outputRoot\import-manifest.json" -Encoding UTF8
$atlases | ForEach-Object { [pscustomobject]@{Name=$_.name; Frames=$_.frames.Count; PixelsPerUnit=$_.pixelsPerUnit; Destination=$_.destination} } | Format-Table -AutoSize

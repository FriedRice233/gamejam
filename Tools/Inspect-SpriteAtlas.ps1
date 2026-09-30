param([string]$OutputPath = 'D:\gamejam-main\ArtDirection\selected-sprites-v02\atlas-inspection.json')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Collections.Generic;
public static class AtlasInspection {
  public static object Inspect(string path, int columns, int rows) {
    using (var image = new Bitmap(path)) {
      int cw = image.Width / columns, ch = image.Height / rows;
      long[] alpha = new long[8];
      var cells = new List<object>();
      for (int row = 0; row < rows; row++) for (int col = 0; col < columns; col++) {
        int minX = cw, minY = ch, maxX = -1, maxY = -1, pixels = 0;
        double sumX = 0, sumY = 0;
        for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++) {
          int a = image.GetPixel(col * cw + x, row * ch + y).A;
          alpha[a == 0 ? 0 : a < 16 ? 1 : a < 64 ? 2 : a < 128 ? 3 : a < 192 ? 4 : a < 250 ? 5 : a < 255 ? 6 : 7]++;
          if (a < 192) continue;
          minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
          minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
          pixels++; sumX += x; sumY += y;
        }
        cells.Add(new { index = row * columns + col, row, col, minX, minY, maxX, maxY,
          width = maxX - minX + 1, height = maxY - minY + 1,
          centerX = (minX + maxX + 1) / 2.0, centerY = (minY + maxY + 1) / 2.0,
          centroidX = sumX / Math.Max(1, pixels), centroidY = sumY / Math.Max(1, pixels), pixels });
      }
      return new { path, width = image.Width, height = image.Height, cellWidth = cw, cellHeight = ch, alpha, cells };
    }
  }
}
'@
$root = 'D:\gamejam-main'
$results = @(
  [AtlasInspection]::Inspect("$root\ArtDirection\selected-sprites-v02\originals\Assets\Graphics\Whole\Melvin Orange.png", 6, 6)
  [AtlasInspection]::Inspect("$root\ArtDirection\selected-sprites-v02\Melvin.png", 6, 6)
  [AtlasInspection]::Inspect("$root\ArtDirection\selected-sprites-v02\originals\Assets\Graphics\Whole\Phillip.png", 5, 6)
  [AtlasInspection]::Inspect("$root\ArtDirection\selected-sprites-v02\Phillip.png", 5, 6)
)
$results | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
foreach ($r in $results) {
  [pscustomobject]@{Path=$r.path; Width=$r.width; Height=$r.height; Alpha=($r.alpha -join ','); FirstCell=$r.cells[0]; MeanWidth=($r.cells | Measure-Object -Property width -Average).Average} | ConvertTo-Json -Depth 4
}

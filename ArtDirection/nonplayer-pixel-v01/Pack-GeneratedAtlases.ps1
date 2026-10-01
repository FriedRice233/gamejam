param([switch]$InspectOnly,[switch]$LibraryOnly)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public class PixelBuffer : IDisposable {
  public Bitmap Image;
  public byte[] Data;
  public int W, H;
  public PixelBuffer(string path) {
    using(var source = new Bitmap(path)) {
      W=source.Width; H=source.Height;
      Image = new Bitmap(W,H,PixelFormat.Format32bppArgb);
      using(var g = Graphics.FromImage(Image)) {
        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
        g.DrawImageUnscaled(source,0,0);
      }
    }
    var bits=Image.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
    Data=new byte[W*H*4]; Marshal.Copy(bits.Scan0,Data,0,Data.Length); Image.UnlockBits(bits);
  }
  public Rectangle Bounds(Rectangle cell, int threshold) {
    int left=cell.Right,top=cell.Bottom,right=-1,bottom=-1;
    for(int y=cell.Top;y<cell.Bottom;y++) for(int x=cell.Left;x<cell.Right;x++) {
      if(Data[(y*W+x)*4+3]<threshold)continue;
      left=Math.Min(left,x); top=Math.Min(top,y); right=Math.Max(right,x); bottom=Math.Max(bottom,y);
    }
    return right<left ? Rectangle.Empty : Rectangle.FromLTRB(left,top,right+1,bottom+1);
  }
  public void Dispose(){Image.Dispose();}
}
public static class AtlasPacking {
  // This only copies/resizes generated artwork into existing Unity rectangles.
  // No drawing, palette replacement, or procedural sprite generation.
  public static object Pack(string source,string output,int width,int height,int cols,int rows,
      int[] indices,int[] rectangles,int[] sourceRectangles,double widthLimit,double heightLimit,bool birthScaling) {
    using(var src=new PixelBuffer(source)) using(var dst=new Bitmap(width,height,PixelFormat.Format32bppArgb)) {
      int count=indices.Length;
      var cells=new Rectangle[count]; var bounds=new Rectangle[count];
      double scale=double.MaxValue;
      for(int i=0;i<count;i++) {
        int index=indices[i],col=index%cols,row=index/cols;
        cells[i]=Rectangle.FromLTRB(col*src.W/cols,row*src.H/rows,(col+1)*src.W/cols,(row+1)*src.H/rows);
        bounds[i]=new Rectangle(sourceRectangles[i*4],sourceRectangles[i*4+1],sourceRectangles[i*4+2],sourceRectangles[i*4+3]);
        if(bounds[i].IsEmpty) throw new Exception("Empty generated frame: "+index+" in "+source);
        if(birthScaling && index>=30) continue;
        double sx=(rectangles[i*4+2]*widthLimit-4)/bounds[i].Width;
        double sy=(rectangles[i*4+3]*heightLimit-4)/bounds[i].Height;
        scale=Math.Min(scale,Math.Min(sx,sy));
      }
      // Same scale for the entire species preserves animation dimensions.
      byte[] target=new byte[width*height*4];
      var reports=new System.Collections.Generic.List<object>();
      for(int i=0;i<count;i++) {
        var b=bounds[i]; int rx=rectangles[i*4],ry=rectangles[i*4+1],rw=rectangles[i*4+2],rh=rectangles[i*4+3];
        double frameScale=Math.Min(scale,Math.Min((rw-4.0)/b.Width,(rh-4.0)/b.Height));
        int dw=Math.Max(1,(int)Math.Round(b.Width*frameScale)),dh=Math.Max(1,(int)Math.Round(b.Height*frameScale));
        int dx=rx+(rw-dw)/2,dy=ry+(rh-dh)/2;
        for(int y=0;y<dh;y++) for(int x=0;x<dw;x++) {
          int sx=b.Left+Math.Min(b.Width-1,(int)((x+0.5)*b.Width/dw));
          int sy=b.Top+Math.Min(b.Height-1,(int)((y+0.5)*b.Height/dh));
          int si=(sy*src.W+sx)*4,di=((dy+y)*width+dx+x)*4;
          Buffer.BlockCopy(src.Data,si,target,di,4);
        }
        reports.Add(new {index=indices[i],sourceBounds=new {x=b.X,y=b.Y,w=b.Width,h=b.Height},
          destination=new {x=dx,y=dy,w=dw,h=dh},slice=new {x=rx,y=ry,w=rw,h=rh},scale=frameScale});
      }
      var bits=dst.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
      Marshal.Copy(target,0,bits.Scan0,target.Length); dst.UnlockBits(bits);
      dst.Save(output,ImageFormat.Png);
      return new {source,output,width,height,frames=count,scale,reports};
    }
  }
  public static object Inspect(string path,int x,int y,int width,int height) {
    using(var p=new PixelBuffer(path)) {
      var b=p.Bounds(new Rectangle(x,y,width,height),192);
      long visible=0,opaque=0,transparent=0;
      for(int i=3;i<p.Data.Length;i+=4){int a=p.Data[i];if(a==0)transparent++;if(a==255)opaque++;if(a>0)visible++;}
      return new {path,width=p.W,height=p.H,bounds=new {x=b.X,y=b.Y,w=b.Width,h=b.Height},visible,opaque,transparent};
    }
  }
}
'@
if($LibraryOnly){return}
$root = 'D:\gamejam-main'
$mapping = Get-Content -LiteralPath "$PSScriptRoot\atlas-mapping.json" -Raw | ConvertFrom-Json
$config = @(
  @{Name='Poppy';Suffix='Whole\Poppy.png';Cols=5;Rows=9;WidthLimit=0.78;HeightLimit=0.72;Birth=$true}
  @{Name='Phillip';Suffix='Whole\Phillip.png';Cols=5;Rows=6;WidthLimit=0.98;HeightLimit=0.98;Birth=$false}
  @{Name='Burg';Suffix='Burg.png';Cols=5;Rows=8;WidthLimit=0.82;HeightLimit=0.76;Birth=$false}
  @{Name='2.0';Suffix='Whole\2.0.png';Cols=3;Rows=2;WidthLimit=0.84;HeightLimit=0.82;Birth=$false}
  @{Name='Big-Al';Suffix='Whole\Big Al.png';Cols=5;Rows=6;WidthLimit=0.85;HeightLimit=0.65;Birth=$false}
  @{Name='Neel';Suffix='Whole\Neel.png';Cols=3;Rows=6;WidthLimit=0.83;HeightLimit=0.61;Birth=$false}
  @{Name='Pakora-Crab';Suffix='Whole\Pakora.png';Cols=5;Rows=6;WidthLimit=0.78;HeightLimit=0.60;Birth=$false}
  @{Name='Funguy';Suffix='Whole\Funguy.png';Cols=3;Rows=2;WidthLimit=0.82;HeightLimit=0.78;Birth=$false}
  @{Name='Shadow-Poppy';Suffix='Shadow Poppu.png';Cols=5;Rows=6;WidthLimit=0.84;HeightLimit=0.72;Birth=$false}
)
New-Item -ItemType Directory -Path "$PSScriptRoot\atlases" -Force | Out-Null
$reports = @()
foreach($c in $config) {
  $m = $mapping | Where-Object Path -eq ('Assets\Graphics\'+$c.Suffix)
  $frames = @($m.Frames | Sort-Object {[int]([regex]::Match($_.Name,'_(\d+)$').Groups[1].Value)})
  if($InspectOnly) {
    $f=$frames[0]
    [AtlasPacking]::Inspect((Join-Path "$PSScriptRoot\originals" $m.Path),$f.X,$f.Y,$f.Width,$f.Height) | ConvertTo-Json -Depth 4
    continue
  }
  $source=Join-Path "$PSScriptRoot\generated" ($c.Name+'.png')
  if(-not(Test-Path -LiteralPath $source)){Write-Host "Pending: $($c.Name)";continue}
  $rects = @($frames | ForEach-Object {$_.X;$_.Y;$_.Width;$_.Height})
  $indices = @($frames | ForEach-Object {[int]([regex]::Match($_.Name,'_(\d+)$').Groups[1].Value)})
  $componentPath = Join-Path $PSScriptRoot ($c.Name+'-source-components.json')
  if(-not(Test-Path -LiteralPath $componentPath)){Write-Host "Pending component inspection: $($c.Name)";continue}
  $components = Get-Content -LiteralPath $componentPath -Raw | ConvertFrom-Json
  $parts = @($components.parts | Sort-Object centerY)
  if($parts.Count -ne $frames.Count){throw "Wrong component count for $($c.Name): $($parts.Count), expected $($frames.Count)"}
  $ordered = @()
  for($start=0;$start -lt $parts.Count;$start+=$c.Cols) {
    $last=[Math]::Min($parts.Count-1,$start+$c.Cols-1)
    $ordered += @($parts[$start..$last] | Sort-Object centerX)
  }
  $sourceRects = @($ordered | ForEach-Object {
    $x=[Math]::Max(0,$_.minX-2); $y=[Math]::Max(0,$_.minY-2)
    $right=[Math]::Min($components.width,$_.maxX+3); $bottom=[Math]::Min($components.height,$_.maxY+3)
    $x;$y;($right-$x);($bottom-$y)
  })
  $output=Join-Path "$PSScriptRoot\atlases" ($c.Name+'.png')
  $report=[AtlasPacking]::Pack($source,$output,$m.Width,$m.Height,$c.Cols,$c.Rows,$indices,$rects,$sourceRects,$c.WidthLimit,$c.HeightLimit,$c.Birth)
  $reports+=$report
  Write-Host "$($c.Name): $($report.frames) frames, $($m.Width) x $($m.Height)"
}
if(-not $InspectOnly) { $reports | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath "$PSScriptRoot\packing-report.json" -Encoding UTF8 }

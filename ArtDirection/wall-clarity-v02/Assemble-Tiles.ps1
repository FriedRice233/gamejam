$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$spec=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'tiles.json') -Raw | ConvertFrom-Json
$projectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$output=Join-Path $projectRoot 'Assets/Textures/ReferenceReef/Reef Walls Detail v02.png'
$paths=@();$rects=@();$cores=@()
foreach($tile in $spec.tiles){
 $path=Join-Path $PSScriptRoot ('tiles/'+$tile.id+'-hd.png')
 if(-not(Test-Path -LiteralPath $path)){throw "Missing generated tile: $path"}
 $paths+=$path
 $rects+=@([int]$tile.x,[int]$tile.y,[int]$tile.width,[int]$tile.height)
 $cores+=@([int]$tile.coreLeft,[int]$tile.coreTop,[int]$tile.coreRight,[int]$tile.coreBottom)
}
# Assembly only: image generation supplies every restored art pixel. This stage
# registers the crop extents and feathers only a narrow seam at each core edge;
# the rest of the overlap belongs exclusively to its core tile. It draws no new art.
Add-Type -ReferencedAssemblies System.Drawing.Common,System.Drawing.Primitives,System.Private.Windows.GdiPlus,System.Private.Windows.Core -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class ReefWallTileAssembler
{
    sealed class Tile
    {
        public int x,y,w,h,l,t,r,b,stride,featherHalfWidth;
        public byte[] pixels;
        public double Weight(double px,double py)
        {
            double f=Math.Max(1,featherHalfWidth);
            double a=l==x?1:Clamp((px-l+f)/(2*f));
            a*=r==x+w?1:Clamp((r+f-px)/(2*f));
            double c=t==y?1:Clamp((py-t+f)/(2*f));
            c*=b==y+h?1:Clamp((b+f-py)/(2*f));
            return a*c;
        }
        static double Clamp(double value) { return Math.Max(0,Math.Min(1,value)); }
    }
    public static int Assemble(string[] paths,int[] rects,int[] cores,int width,int height,int scale,string output)
    {
        var tiles=new Tile[paths.Length];
        for(int i=0;i<paths.Length;i++)
        {
            int q=i*4;
            var tile=new Tile{x=rects[q]*scale,y=rects[q+1]*scale,w=rects[q+2]*scale,h=rects[q+3]*scale,
                l=cores[q]*scale,t=cores[q+1]*scale,r=cores[q+2]*scale,b=cores[q+3]*scale,
                featherHalfWidth=2*scale};
            using(var source=new Bitmap(paths[i]))
            using(var resized=new Bitmap(tile.w,tile.h,PixelFormat.Format32bppArgb))
            {
                if(source.Width<rects[q+2]*2 || source.Height<rects[q+3]*2)
                    throw new InvalidOperationException("Generated tile has insufficient native detail: "+paths[i]);
                using(var g=Graphics.FromImage(resized))
                {
                    g.CompositingMode=CompositingMode.SourceCopy;
                    g.InterpolationMode=InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.DrawImage(source,new Rectangle(0,0,tile.w,tile.h),0,0,source.Width,source.Height,GraphicsUnit.Pixel);
                }
                var bits=resized.LockBits(new Rectangle(0,0,tile.w,tile.h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                tile.stride=bits.Stride;tile.pixels=new byte[bits.Stride*tile.h];
                Marshal.Copy(bits.Scan0,tile.pixels,0,tile.pixels.Length);resized.UnlockBits(bits);
            }
            tiles[i]=tile;
        }
        int outWidth=width*scale,outHeight=height*scale,uncovered=0;
        using(var result=new Bitmap(outWidth,outHeight,PixelFormat.Format32bppArgb))
        {
            var bits=result.LockBits(new Rectangle(0,0,outWidth,outHeight),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            byte[] pixels=new byte[bits.Stride*outHeight];
            for(int y=0;y<outHeight;y++)
            for(int x=0;x<outWidth;x++)
            {
                double blue=0,green=0,red=0,weight=0;
                foreach(var tile in tiles)
                {
                    if(x<tile.x || x>=tile.x+tile.w || y<tile.y || y>=tile.y+tile.h)continue;
                    double w=tile.Weight(x+.5,y+.5);
                    int at=(y-tile.y)*tile.stride+(x-tile.x)*4;
                    blue+=tile.pixels[at]*w;green+=tile.pixels[at+1]*w;red+=tile.pixels[at+2]*w;weight+=w;
                }
                int target=y*bits.Stride+x*4;
                if(weight<=0){uncovered++;continue;}
                pixels[target]=(byte)Math.Round(blue/weight);pixels[target+1]=(byte)Math.Round(green/weight);
                pixels[target+2]=(byte)Math.Round(red/weight);pixels[target+3]=255;
            }
            Marshal.Copy(pixels,0,bits.Scan0,pixels.Length);result.UnlockBits(bits);
            if(uncovered>0)throw new InvalidOperationException("Tile assembly left uncovered pixels: "+uncovered);
            result.Save(output,ImageFormat.Png);
        }
        return uncovered;
    }
}
'@
$uncovered=[ReefWallTileAssembler]::Assemble([string[]]$paths,[int[]]$rects,[int[]]$cores,[int]$spec.sourceWidth,[int]$spec.sourceHeight,[int]$spec.outputScale,$output)
$report=[ordered]@{output=$output;width=$spec.sourceWidth*$spec.outputScale;height=$spec.sourceHeight*$spec.outputScale;generatedTiles=$paths.Count;uncoveredPixels=$uncovered;featherHalfWidthSourcePixels=2;featherHalfWidthOutputPixels=2*$spec.outputScale;method='Registered nearest-neighbor tile assembly with core-exclusive overlap and narrow seam feathering';sourceArt='Built-in image_gen restoration from original registered crops'}
$report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'assembly.json') -Encoding utf8
$report | ConvertTo-Json

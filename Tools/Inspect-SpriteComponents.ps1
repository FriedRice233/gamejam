param([string]$ImagePath, [string]$OutputPath)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Collections.Generic;
public static class SpriteComponents {
 public static object Inspect(string path) {
  using (var image = new Bitmap(path)) {
   int w = image.Width, h = image.Height;
   var occupied = new bool[w*h];
   for (int y=0;y<h;y++) for(int x=0;x<w;x++) occupied[y*w+x] = image.GetPixel(x,y).A >= 128;
   var queue = new int[w*h]; var parts = new List<object>();
   for(int start=0;start<occupied.Length;start++) {
    if(!occupied[start]) continue;
    int head=0, tail=1, minX=w, minY=h, maxX=0, maxY=0;
    queue[0]=start; occupied[start]=false;
    while(head<tail) {
     int p=queue[head++], x=p%w, y=p/w;
     minX=Math.Min(minX,x); minY=Math.Min(minY,y); maxX=Math.Max(maxX,x); maxY=Math.Max(maxY,y);
     for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++) {
      int nx=x+dx, ny=y+dy;
      if(nx<0||ny<0||nx>=w||ny>=h) continue;
      int n=ny*w+nx;
      if(!occupied[n]) continue; occupied[n]=false; queue[tail++]=n;
     }
    }
    if(tail>=1000) parts.Add(new {minX,minY,maxX,maxY,width=maxX-minX+1,height=maxY-minY+1,centerX=(minX+maxX+1)/2.0,centerY=(minY+maxY+1)/2.0,pixels=tail});
   }
   return new {path,width=w,height=h,parts};
  }
 }
}
'@
$result = [SpriteComponents]::Inspect($ImagePath)
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
$result.parts | Sort-Object centerY,centerX | Format-Table -AutoSize

# Removes any opaque component whose bounding box spans (nearly) the whole image (a stray frame), then crops to the remaining content.
param([string]$In, [string]$Out)
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Imaging;
public static class DeRing {
  public static void Run(string inp, string outp) {
    var src = new Bitmap(inp); int w = src.Width, h = src.Height;
    var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp)) g.DrawImage(src, 0, 0, w, h); src.Dispose();
    var d = bmp.LockBits(new Rectangle(0,0,w,h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
    int st = d.Stride; byte[] px = new byte[st*h]; System.Runtime.InteropServices.Marshal.Copy(d.Scan0, px, 0, px.Length);
    var seen = new bool[w*h];
    for (int s = 0; s < w*h; s++) {
      if (seen[s] || px[(s/w)*st + (s%w)*4 + 3] < 20) continue;
      var comp = new List<int>(); var q = new Queue<int>(); q.Enqueue(s); seen[s] = true;
      int x0=w,x1=0,y0=h,y1=0;
      while (q.Count>0) { int k=q.Dequeue(); comp.Add(k); int x=k%w,y=k/w; if(x<x0)x0=x; if(x>x1)x1=x; if(y<y0)y0=y; if(y>y1)y1=y;
        for (int dy=-1;dy<=1;dy++) for (int dx=-1;dx<=1;dx++) { int nx=x+dx, ny=y+dy; if(nx<0||ny<0||nx>=w||ny>=h) continue; int n=ny*w+nx; if(seen[n]) continue; if(px[ny*st+nx*4+3]<20) continue; seen[n]=true; q.Enqueue(n);} }
      if ((x1-x0+1) > w*0.96 && (y1-y0+1) > h*0.96) foreach (int k in comp) px[(k/w)*st+(k%w)*4+3] = 0;
    }
    int minx=w,maxx=0,miny=h,maxy=0;
    for (int y=0;y<h;y++) for (int x=0;x<w;x++) if (px[y*st+x*4+3]>=20) { if(x<minx)minx=x; if(x>maxx)maxx=x; if(y<miny)miny=y; if(y>maxy)maxy=y; }
    System.Runtime.InteropServices.Marshal.Copy(px, 0, d.Scan0, px.Length); bmp.UnlockBits(d);
    int cw=((maxx-minx+1)+3)/4*4, ch=((maxy-miny+1)+3)/4*4;
    var o = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(o)) { g.Clear(Color.Transparent); g.DrawImage(bmp, new Rectangle(0,0,maxx-minx+1,maxy-miny+1), new Rectangle(minx,miny,maxx-minx+1,maxy-miny+1), GraphicsUnit.Pixel); }
    o.Save(outp, ImageFormat.Png); Console.WriteLine(cw + "x" + ch + " -> " + outp);
  }
}
"@ -ReferencedAssemblies System.Drawing
[DeRing]::Run((Resolve-Path $In), (Join-Path (Get-Location) $Out))

# Cut a subject off a flat-colour background. The key colour is sampled from the image corners, so the exact blue does not matter.
# Only background connected to the image edge is removed, so blue-ish things inside the drawing are safe.
param([string]$In, [string]$Out, [int]$MaxSize = 512, [int]$Tol = 60, [int]$PocketTol = 38)
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Imaging;
public static class Chroma {
  public static Bitmap Run(string path, int tol, int maxSize, int pocketTol) {
    var src = new Bitmap(path); int w = src.Width, h = src.Height;
    var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp)) g.DrawImage(src, 0, 0, w, h);
    src.Dispose();
    var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
    int stride = data.Stride; byte[] px = new byte[stride * h];
    System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
    // key colour = average of the four 12x12 corner patches
    long kr = 0, kg = 0, kb = 0, n = 0;
    int[] cx = { 0, w-12, 0, w-12 }, cy = { 0, 0, h-12, h-12 };
    for (int c = 0; c < 4; c++) for (int y = 0; y < 12; y++) for (int x = 0; x < 12; x++) { int i = (cy[c]+y)*stride + (cx[c]+x)*4; kb += px[i]; kg += px[i+1]; kr += px[i+2]; n++; }
    int KR = (int)(kr/n), KG = (int)(kg/n), KB = (int)(kb/n);
    Console.WriteLine("key colour: " + KR + "," + KG + "," + KB);
    Func<int,int,int> dist = delegate(int x, int y) { int i = y*stride + x*4; int dr = px[i+2]-KR, dg = px[i+1]-KG, db = px[i]-KB; return (int)Math.Sqrt(dr*dr + dg*dg + db*db); };
    var bg = new bool[w*h]; var q = new Queue<int>();
    Action<int,int> push = delegate(int x, int y) { if (x<0||y<0||x>=w||y>=h) return; int k=y*w+x; if (bg[k]) return; if (dist(x,y) > tol) return; bg[k]=true; q.Enqueue(k); };
    for (int x = 0; x < w; x++) { push(x, 0); push(x, h-1); }
    for (int y = 0; y < h; y++) { push(0, y); push(w-1, y); }
    while (q.Count > 0) { int k = q.Dequeue(); int x = k % w, y = k / w; push(x+1,y); push(x-1,y); push(x,y+1); push(x,y-1); }
    // enclosed pockets (between legs, under the arm, behind the tail): the key colour is a flat blue that the drawing never uses,
    // so anything within tolerance of it is background even when it is not connected to the image edge.
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (!bg[y*w+x] && dist(x, y) <= pocketTol) bg[y*w+x] = true;
    // soft edge: pixels next to the background fade by how close they are to the key colour, and lose their blue tint
    var alpha = new byte[w*h]; for (int k = 0; k < alpha.Length; k++) alpha[k] = bg[k] ? (byte)0 : (byte)255;
    for (int pass = 0; pass < 3; pass++) {
      var next = (byte[])alpha.Clone();
      for (int y = 1; y < h-1; y++) for (int x = 1; x < w-1; x++) {
        int k = y*w+x; if (alpha[k] == 0) continue;
        bool near = alpha[k-1]<255 || alpha[k+1]<255 || alpha[k-w]<255 || alpha[k+w]<255;
        if (!near) continue;
        int d = dist(x, y);
        if (d < tol * 2) { next[k] = (byte)Math.Min((int)alpha[k], Math.Max(0, (d - tol) * 255 / Math.Max(1, tol))); }
        int i = y*stride + x*4; int cap = Math.Max(px[i+2], px[i+1]); if (px[i] > cap) px[i] = (byte)cap;   // despill: no blue fringe
      }
      alpha = next;
    }
    // drop stray specks: keep only connected pieces at least 3% the size of the largest piece
    var lab = new int[w*h]; var compSize = new List<int>(); compSize.Add(0);
    for (int k0 = 0; k0 < alpha.Length; k0++) { if (alpha[k0] <= 20 || lab[k0] != 0) continue; int id = compSize.Count; int cnt = 0; var qq = new Queue<int>(); qq.Enqueue(k0); lab[k0] = id;
      while (qq.Count > 0) { int k = qq.Dequeue(); cnt++; int x = k % w, y = k / w;
        if (x > 0 && alpha[k-1] > 20 && lab[k-1] == 0) { lab[k-1] = id; qq.Enqueue(k-1); }
        if (x < w-1 && alpha[k+1] > 20 && lab[k+1] == 0) { lab[k+1] = id; qq.Enqueue(k+1); }
        if (y > 0 && alpha[k-w] > 20 && lab[k-w] == 0) { lab[k-w] = id; qq.Enqueue(k-w); }
        if (y < h-1 && alpha[k+w] > 20 && lab[k+w] == 0) { lab[k+w] = id; qq.Enqueue(k+w); } }
      compSize.Add(cnt); }
    int biggest = 0; foreach (int sz in compSize) if (sz > biggest) biggest = sz;
    for (int k = 0; k < alpha.Length; k++) if (alpha[k] > 0 && (lab[k] == 0 || compSize[lab[k]] < biggest * 0.03)) alpha[k] = 0;
    int minX = w, minY = h, maxX = -1, maxY = -1;
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
      int i = y*stride + x*4; px[i+3] = alpha[y*w+x];
      if (alpha[y*w+x] > 20) { if (x<minX)minX=x; if (x>maxX)maxX=x; if (y<minY)minY=y; if (y>maxY)maxY=y; }
    }
    System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length); bmp.UnlockBits(data);
    int pad = 6; minX=Math.Max(0,minX-pad); minY=Math.Max(0,minY-pad); maxX=Math.Min(w-1,maxX+pad); maxY=Math.Min(h-1,maxY+pad);
    var crop = bmp.Clone(new Rectangle(minX, minY, maxX-minX+1, maxY-minY+1), PixelFormat.Format32bppArgb); bmp.Dispose();
    float s = Math.Min(1f, (float)maxSize / Math.Max(crop.Width, crop.Height));
    int nw = Math.Max(1, (int)(crop.Width * s)), nh = Math.Max(1, (int)(crop.Height * s));
    int pw = (nw + 3) / 4 * 4, ph = (nh + 3) / 4 * 4;
    var outBmp = new Bitmap(pw, ph, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(outBmp)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; g.DrawImage(crop, (pw - nw) / 2, ph - nh, nw, nh); }
    crop.Dispose(); return outBmp;
  }
}
"@ -ReferencedAssemblies System.Drawing
$r = [Chroma]::Run((Resolve-Path $In).Path, $Tol, $MaxSize, $PocketTol)
$r.Save($Out, [Drawing.Imaging.ImageFormat]::Png); "{0}x{1} -> $Out" -f $r.Width, $r.Height; $r.Dispose()

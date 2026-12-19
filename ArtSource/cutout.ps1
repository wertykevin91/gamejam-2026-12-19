# Cut a hand-drawn subject off a white page.
# Colour alone cannot work (white fur == white paper), so: close the gaps in the ink outline, take the filled silhouette,
# then only clean a thin band at the silhouette edge where paper-white pixels connect to the outside.
param([string]$In, [string]$Out, [int]$MaxSize = 512, [int]$Threshold = 228, [int]$CloseR = 10, [int]$Band = 8, [int]$InkThr = 215)
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Imaging;
public static class Cutout {
  static bool[] Dilate(bool[] a, int w, int h, int r) {
    var tmp = new bool[w*h]; var res = new bool[w*h];
    for (int y = 0; y < h; y++) { var pre = new int[w+1]; for (int x = 0; x < w; x++) pre[x+1] = pre[x] + (a[y*w+x] ? 1 : 0);
      for (int x = 0; x < w; x++) { int lo = Math.Max(0, x-r), hi = Math.Min(w-1, x+r); tmp[y*w+x] = pre[hi+1] - pre[lo] > 0; } }
    for (int x = 0; x < w; x++) { var pre = new int[h+1]; for (int y = 0; y < h; y++) pre[y+1] = pre[y] + (tmp[y*w+x] ? 1 : 0);
      for (int y = 0; y < h; y++) { int lo = Math.Max(0, y-r), hi = Math.Min(h-1, y+r); res[y*w+x] = pre[hi+1] - pre[lo] > 0; } }
    return res;
  }
  static bool[] Erode(bool[] a, int w, int h, int r) {
    var inv = new bool[w*h]; for (int i = 0; i < inv.Length; i++) inv[i] = !a[i];
    var d = Dilate(inv, w, h, r); var res = new bool[w*h]; for (int i = 0; i < res.Length; i++) res[i] = !d[i]; return res;
  }
  static bool[] Flood(bool[] passable, int w, int h) {
    var seen = new bool[w*h]; var q = new Queue<int>();
    Action<int,int> push = delegate(int x, int y) { if (x<0||y<0||x>=w||y>=h) return; int k=y*w+x; if (seen[k]||!passable[k]) return; seen[k]=true; q.Enqueue(k); };
    for (int x = 0; x < w; x++) { push(x, 0); push(x, h-1); }
    for (int y = 0; y < h; y++) { push(0, y); push(w-1, y); }
    while (q.Count > 0) { int k = q.Dequeue(); int x = k % w, y = k / w; push(x+1,y); push(x-1,y); push(x,y+1); push(x,y-1); }
    return seen;
  }
  public static Bitmap Run(string path, int thr, int maxSize, int closeR, int band, int inkThr) {
    var src = new Bitmap(path); int w = src.Width, h = src.Height;
    var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp)) g.DrawImage(src, 0, 0, w, h);
    src.Dispose();
    var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
    int stride = data.Stride; byte[] px = new byte[stride * h];
    System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
    var minc = new int[w*h];
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int i = y*stride + x*4; minc[y*w+x] = Math.Min(px[i], Math.Min(px[i+1], px[i+2])); }
    var ink = new bool[w*h]; for (int k = 0; k < ink.Length; k++) ink[k] = minc[k] < inkThr;
    // 1. silhouette: close outline gaps, flood the outside, everything else (ink + enclosed white) is subject
    var dil = Dilate(ink, w, h, closeR);
    var pass = new bool[w*h]; for (int k = 0; k < pass.Length; k++) pass[k] = !dil[k];
    var outsideD = Flood(pass, w, h);
    var sil = new bool[w*h]; for (int k = 0; k < sil.Length; k++) sil[k] = !outsideD[k];
    var mask = Erode(sil, w, h, closeR); for (int k = 0; k < mask.Length; k++) if (ink[k]) mask[k] = true;
    // 2. thin edge band: paper-white pixels that connect to the outside the old way are removed, but only near the silhouette edge
    var pass0 = new bool[w*h]; for (int k = 0; k < pass0.Length; k++) pass0[k] = minc[k] >= thr;
    var bg0 = Flood(pass0, w, h);
    var inner = Erode(mask, w, h, band);
    var bg = new bool[w*h];
    for (int k = 0; k < bg.Length; k++) bg[k] = !mask[k] || (!inner[k] && bg0[k]);
    // 3. alpha, with a short fade on near-white pixels touching the cut so no white halo remains
    var alpha = new byte[w*h]; for (int k = 0; k < alpha.Length; k++) alpha[k] = bg[k] ? (byte)0 : (byte)255;
    for (int pass2 = 0; pass2 < 2; pass2++) {
      var next = (byte[])alpha.Clone();
      for (int y = 1; y < h-1; y++) for (int x = 1; x < w-1; x++) {
        int k = y*w+x; if (alpha[k] == 0) continue;
        bool near = alpha[k-1]<255 || alpha[k+1]<255 || alpha[k-w]<255 || alpha[k+w]<255;
        if (!near) continue;
        int mn = minc[k];
        if (mn > 170) next[k] = (byte)Math.Max(0, (255 - mn) * 255 / 85);
      }
      alpha = next;
    }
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
    int pw = (nw + 3) / 4 * 4, ph = (nh + 3) / 4 * 4;   // multiples of 4 so Unity can compress the texture
    var outBmp = new Bitmap(pw, ph, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(outBmp)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality; g.DrawImage(crop, (pw - nw) / 2, ph - nh, nw, nh); }
    crop.Dispose(); return outBmp;
  }
}
"@ -ReferencedAssemblies System.Drawing
$r = [Cutout]::Run((Resolve-Path $In).Path, $Threshold, $MaxSize, $CloseR, $Band, $InkThr)
$r.Save($Out, [Drawing.Imaging.ImageFormat]::Png); "{0}x{1} -> $Out" -f $r.Width, $r.Height; $r.Dispose()

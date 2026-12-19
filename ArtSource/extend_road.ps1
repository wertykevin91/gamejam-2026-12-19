# Extend the road at the bottom of a painted backdrop.
# 1. crop the cream paper border off the picture,
# 2. extend the bottom by reflecting the last few rows of road up and down (reflection is seamless: the seam row is identical on both sides).
# The rows that are reflected come from the plain tarmac, so no kerb or foliage gets repeated.
param(
  [string]$In, [string]$Out,
  [int]$CropTop = 6, [int]$CropBottom = 22, [int]$CropSide = 2,
  [int]$Extra = 420,      # rows added at the bottom
  [int]$SrcRows = 60      # how many of the lowest rows are reflected back and forth
)
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class RoadExt {
  public static Bitmap Run(string path, int top, int bottom, int side, int extra, int srcRows) {
    var src = new Bitmap(path); int w = src.Width, h = src.Height;
    int nw = w - 2 * side, oh = h - top - bottom;
    var outB = new Bitmap(nw, oh + extra, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(outB)) { g.DrawImage(src, new Rectangle(0, 0, nw, oh), side, top, nw, oh, GraphicsUnit.Pixel); }
    var data = outB.LockBits(new Rectangle(0, 0, nw, oh + extra), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
    int stride = data.Stride; var px = new byte[stride * (oh + extra)];
    Marshal.Copy(data.Scan0, px, 0, px.Length);
    for (int k = 0; k < extra; k++) {
      int p = k % (2 * srcRows);
      int sr = p < srcRows ? oh - 1 - p : oh - srcRows + (p - srcRows);   // down the last rows, then back up, repeating
      Buffer.BlockCopy(px, sr * stride, px, (oh + k) * stride, nw * 4);
    }
    Marshal.Copy(px, 0, data.Scan0, px.Length); outB.UnlockBits(data);
    src.Dispose(); return outB;
  }
}
"@ -ReferencedAssemblies System.Drawing
$r = [RoadExt]::Run((Resolve-Path $In).Path, $CropTop, $CropBottom, $CropSide, $Extra, $SrcRows)
$r.Save($Out, [Drawing.Imaging.ImageFormat]::Png)
"{0}x{1} -> {2}   (painting rows: {3}, extension rows: {4})" -f $r.Width, $r.Height, $Out, ($r.Height - $Extra), $Extra
$r.Dispose()

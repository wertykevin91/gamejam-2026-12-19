# Composite a cutout over a flat colour so holes and halos are obvious. Optionally crop+zoom a region.
param([string]$In, [string]$Out, [string]$Color = "0,200,255", [int]$X = 0, [int]$Y = 0, [int]$W = 0, [int]$H = 0, [int]$Zoom = 1)
Add-Type -AssemblyName System.Drawing
$s = [Drawing.Bitmap]::FromFile((Resolve-Path $In).Path)
if ($W -le 0) { $W = $s.Width; $H = $s.Height }
$c = [int[]]($Color -split ","); $b = New-Object Drawing.Bitmap ($W*$Zoom), ($H*$Zoom)
$g = [Drawing.Graphics]::FromImage($b); $g.Clear([Drawing.Color]::FromArgb(255,$c[0],$c[1],$c[2])); $g.InterpolationMode = "NearestNeighbor"
$g.DrawImage($s, (New-Object Drawing.Rectangle 0,0,($W*$Zoom),($H*$Zoom)), $X, $Y, $W, $H, [Drawing.GraphicsUnit]::Pixel)
$b.Save((Join-Path (Get-Location) $Out)); $s.Dispose(); $b.Dispose(); "wrote $Out"

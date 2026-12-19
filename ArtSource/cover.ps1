# Builds the GamePix cover (1360x850): close-up of the tiger server from his own art, plus the title below. Nothing is generated.
# Usage: powershell -File cover.ps1 [-Out cover_nasi_kandar_rush.png]
param([string]$Out = "cover_nasi_kandar_rush.png", [string]$Title = "NASI KANDAR RUSH")
Add-Type -AssemblyName System.Drawing
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$W = 1360; $H = 850; $bandTop = 640

$bmp = New-Object Drawing.Bitmap $W, $H, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'; $g.TextRenderingHint = 'AntiAliasGridFit'

# warm background: lighter in the middle, deeper at the edges
$gp = New-Object Drawing.Drawing2D.GraphicsPath; $gp.AddEllipse(-$W * 0.25, -$H * 0.4, $W * 1.5, $H * 1.5)
$br = New-Object Drawing.Drawing2D.PathGradientBrush $gp
$br.CenterColor = [Drawing.Color]::FromArgb(255, 255, 228, 92); $br.SurroundColors = @([Drawing.Color]::FromArgb(255, 240, 160, 30))
$g.FillRectangle($br, 0, 0, $W, $H)

# the tiger: head, ladle and shoulders only (top 420px of his 800px picture), scaled up
$tiger = [Drawing.Image]::FromFile((Join-Path $here "tiger_full_cut.png"))
$srcH = 420; $scale = 1.55
$dw = [int]($tiger.Width * $scale); $dh = [int]($srcH * $scale)
$g.DrawImage($tiger, (New-Object Drawing.Rectangle ([int](($W - $dw) / 2)), 14, $dw, $dh), 0, 0, $tiger.Width, $srcH, [Drawing.GraphicsUnit]::Pixel)
$tiger.Dispose()

# dark counter band across the bottom: hides the crop line, and carries the title
$band = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 17, 20, 30))
$g.FillRectangle($band, 0, $bandTop, $W, $H - $bandTop)
$line = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 255, 224, 13))
$g.FillRectangle($line, 0, $bandTop, $W, 8)

# title: Luckiest Guy, white with a thick black outline (same look as the game)
$pfc = New-Object Drawing.Text.PrivateFontCollection
$font = (Resolve-Path (Join-Path $here "..\Assets\Resources\Fonts\LuckiestGuy-Regular.ttf")).Path
$pfc.AddFontFile($font); $fam = $pfc.Families[0]
$fmt = New-Object Drawing.StringFormat; $fmt.Alignment = 'Center'; $fmt.LineAlignment = 'Center'
$probe = New-Object Drawing.Drawing2D.GraphicsPath; $probe.AddString($Title, $fam, 0, 100, (New-Object Drawing.PointF 0, 0), $fmt)
$em = 100 * 1120 / $probe.GetBounds().Width
$path = New-Object Drawing.Drawing2D.GraphicsPath
$cy = $bandTop + 8 + ($H - $bandTop - 8) / 2
$path.AddString($Title, $fam, 0, $em, (New-Object Drawing.PointF ($W / 2), $cy), $fmt)
$pen = New-Object Drawing.Pen ([Drawing.Color]::Black), ($em * 0.11); $pen.LineJoin = 'Round'
$g.DrawPath($pen, $path)
$g.FillPath([Drawing.Brushes]::White, $path)

$g.Dispose()
$bmp.Save((Join-Path $here $Out), [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
$fi = Get-Item (Join-Path $here $Out); "{0}x{1}, {2:N0} KB -> {3}" -f $W, $H, ($fi.Length / 1KB), $fi.Name

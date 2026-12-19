param([string]$Out, [string]$List)
$Files = $List.Split(",")
Add-Type -AssemblyName System.Drawing
$cell=256; $cols=5; $rows=[math]::Ceiling($Files.Count/$cols)
$bmp=New-Object System.Drawing.Bitmap ($cell*$cols),($cell*$rows)
$g=[System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::FromArgb(70,70,70))
for($i=0;$i -lt $Files.Count;$i++){ if(Test-Path $Files[$i]){ $im=[System.Drawing.Image]::FromFile((Resolve-Path $Files[$i])); $s=[math]::Min(($cell-8)/$im.Width,($cell-8)/$im.Height); $w=$im.Width*$s;$h=$im.Height*$s
 $g.DrawImage($im,($i%$cols)*$cell+($cell-$w)/2,[math]::Floor($i/$cols)*$cell+($cell-$h)/2,$w,$h); $im.Dispose() } }
$bmp.Save($Out); $g.Dispose(); $bmp.Dispose()

# Draws glide.ico: the orange pointer on a dark tile, at every size Windows asks for.
Add-Type -AssemblyName System.Drawing
$sizes=16,20,24,32,48,64,256; $png=foreach($s in $sizes){ $b=New-Object Drawing.Bitmap $s,$s; $g=[Drawing.Graphics]::FromImage($b); $g.SmoothingMode='AntiAlias'
 $r=$s*.44; $p=New-Object Drawing.Drawing2D.GraphicsPath; $p.AddArc(0,0,$r,$r,180,90);$p.AddArc($s-$r-1,0,$r,$r,270,90);$p.AddArc($s-$r-1,$s-$r-1,$r,$r,0,90);$p.AddArc(0,$s-$r-1,$r,$r,90,90);$p.CloseFigure()
 $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml('#1B1D20'))),$p)
 [Drawing.PointF[]]$t=@((.24,.24),(.80,.45),(.57,.56),(.46,.80))|%{New-Object Drawing.PointF ($_[0]*$s),($_[1]*$s)}
 $g.FillPolygon((New-Object Drawing.SolidBrush ([Drawing.ColorTranslator]::FromHtml('#F2692B'))),$t); $g.Dispose(); $m=New-Object IO.MemoryStream; $b.Save($m,'Png'); ,$m.ToArray() }
$o=New-Object IO.MemoryStream; $w=New-Object IO.BinaryWriter $o; $w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]$sizes.Count); $at=6+16*$sizes.Count
for($i=0;$i -lt $sizes.Count;$i++){ $d=[byte]($sizes[$i]%256); $w.Write($d);$w.Write($d);$w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]32);$w.Write([uint32]$png[$i].Length);$w.Write([uint32]$at); $at+=$png[$i].Length }
foreach($x in $png){$w.Write([byte[]]$x)}; [IO.File]::WriteAllBytes("$PSScriptRoot\glide.ico",$o.ToArray())

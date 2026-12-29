# Puts finished copies and an original side by side. Usage: sheet.ps1 out original copy...
param($out,$orig,[string[]]$f) Add-Type -AssemblyName System.Drawing; $o=New-Object Drawing.Bitmap 1500,900; $g=[Drawing.Graphics]::FromImage($o); $i=0
foreach($p in $f){ $b=[Drawing.Image]::FromFile((Resolve-Path $p)); $g.DrawImage($b,(New-Object Drawing.Rectangle (($i%2)*750),([Math]::Floor($i/2)*450),745,430),(New-Object Drawing.Rectangle 200,150,500,290),'Pixel'); $b.Dispose(); $i++ }
$b=[Drawing.Image]::FromFile($orig); $g.DrawImage($b,(($i%2)*750),([Math]::Floor($i/2)*450),745,430); $o.Save((Join-Path (Get-Location) $out))

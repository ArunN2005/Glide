# Drives the real bar over a test page and photographs only that area. Usage: uishot.ps1 -out dir -text "..." -at 500,1500
param($exe,$out,$text,[int[]]$at,[switch]$settings,$scope='Glide test')
Add-Type -AssemblyName System.Drawing,System.Windows.Forms
Add-Type @'
using System;using System.Text;using System.Runtime.InteropServices;public static class U{[DllImport("user32")]public static extern bool SetProcessDpiAwarenessContext(IntPtr p);[DllImport("user32")]public static extern IntPtr GetForegroundWindow();[DllImport("user32")]public static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);[DllImport("user32")]public static extern bool SetForegroundWindow(IntPtr h);}
'@
[void][U]::SetProcessDpiAwarenessContext([IntPtr](-4))
$env:GLIDE_VISIBLE='1'; $p=Start-Process $exe -ArgumentList '--demo',"`"$scope`"",$(if($settings){'settings'}else{'bar'}) -PassThru; Start-Sleep -m 2300
function Shot($n){ $b=[Windows.Forms.SystemInformation]::VirtualScreen; $i=New-Object Drawing.Bitmap $b.Width,$b.Height; $g=[Drawing.Graphics]::FromImage($i); $g.CopyFromScreen($b.X,$b.Y,0,0,$i.Size); $i.Save("$out\$n.png"); $g.Dispose();$i.Dispose() }
[uint32]$fp=0; [void][U]::GetWindowThreadProcessId([U]::GetForegroundWindow(),[ref]$fp)
if($fp -ne $p.Id){ "bar is not focused, not typing"; Stop-Process -Id $p.Id; exit 1 }
Shot 'start'
if($text){ [Windows.Forms.SendKeys]::SendWait($text+'{ENTER}'); $sw=[Diagnostics.Stopwatch]::StartNew(); foreach($t in $at){ $w=$t-$sw.ElapsedMilliseconds; if($w -gt 0){Start-Sleep -m $w}; Shot "t$t" } }
if(!$p.HasExited){ Stop-Process -Id $p.Id }

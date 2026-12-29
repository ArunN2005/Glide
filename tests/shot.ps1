# Saves a picture of one window by title. Usage: shot.ps1 <title regex> <out.png> [width]
param($title,$out,[int]$w=1200); Add-Type -AssemblyName System.Drawing
Add-Type 'using System;using System.Runtime.InteropServices;public class S{[DllImport("user32")]public static extern bool SetProcessDpiAwarenessContext(IntPtr p);[DllImport("dwmapi")]public static extern int DwmGetWindowAttribute(IntPtr h,int a,out R r,int s);public struct R{public int l,t,r,b;}}'
[void][S]::SetProcessDpiAwarenessContext([IntPtr](-4)); $p=Get-Process | ? { $_.MainWindowHandle -ne 0 -and $_.MainWindowTitle -match $title } | select -First 1; if(!$p){"no window";exit 1}
$r=New-Object S+R; [void][S]::DwmGetWindowAttribute($p.MainWindowHandle,9,[ref]$r,16); $b=New-Object Drawing.Bitmap ($r.r-$r.l),($r.b-$r.t); $g=[Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($r.l,$r.t,0,0,$b.Size)
$h=[int]($b.Height*$w/$b.Width); (New-Object Drawing.Bitmap $b,$w,$h).Save($out)

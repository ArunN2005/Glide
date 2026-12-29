# The same check in an ordinary Windows app: point in Calculator, then bring another window forward.
Add-Type -AssemblyName System.Windows.Forms; $exe=Resolve-Path "$PSScriptRoot\..\bin\Release\net8.0-windows\Glide.exe"; $mine=!(Get-Process CalculatorApp -EA 0); Start-Process calc; Start-Sleep -m 1800
$i=New-Object Diagnostics.ProcessStartInfo $exe,'--scope "^Calculator$" --window "^Calculator$" --do "point {Seven} Press this" --marks 5'; $i.RedirectStandardOutput=$true; $i.UseShellExecute=$false; $p=[Diagnostics.Process]::Start($i)
while(($l=$p.StandardOutput.ReadLine()) -ne $null -and $l -notmatch 'shown'){$l}; $l; Start-Sleep -m 1200
$f=New-Object Windows.Forms.Form; $f.Text='Another window'; $f.Show(); $c=New-Object -ComObject WScript.Shell; [void]$c.AppActivate($PID); $f.Activate(); $w=[Diagnostics.Stopwatch]::StartNew(); while(!$p.HasExited -and $w.ElapsedMilliseconds -lt 6000){[Windows.Forms.Application]::DoEvents(); Start-Sleep -m 20}
$r=$p.StandardOutput.ReadToEnd(); $r; if($r -match 'removed' -and $w.ElapsedMilliseconds -lt 2500){"PASS calculator"}else{"FAIL calculator $($w.ElapsedMilliseconds)"}; $f.Close(); if($mine){Get-Process CalculatorApp -EA 0 | Stop-Process}

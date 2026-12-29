# A made-up window for tests. stuck: stops answering after a moment, as a hung program does. brief: closes itself after 4 seconds.
param([string]$kind = 'stuck')
Add-Type -AssemblyName System.Windows.Forms
$f = New-Object System.Windows.Forms.Form; $f.Text = "Glide test $kind"; $f.Width = 500; $f.Height = 300; $f.StartPosition = 'Manual'; $f.Left = 300; $f.Top = 200
$b = New-Object System.Windows.Forms.Button; $b.Text = 'Nothing here'; $b.Width = 200; $f.Controls.Add($b)
$t = New-Object System.Windows.Forms.Timer; $t.Interval = $(if ($kind -eq 'stuck') { 1500 } else { 4000 }); $t.add_Tick({ $t.Stop(); if ($kind -eq 'stuck') { [System.Threading.Thread]::Sleep(60000) }; $f.Close() }); $t.Start()
[System.Windows.Forms.Application]::Run($f)

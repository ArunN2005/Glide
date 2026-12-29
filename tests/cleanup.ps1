# Stops only browsers launched by these tests (they use a glide-test- temporary profile).
Get-CimInstance Win32_Process | Where-Object { $_.Name -in 'chrome.exe','msedge.exe' -and $_.CommandLine -match '--user-data-dir=\S*glide-test-' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Get-ChildItem $env:TEMP -Directory -Filter 'glide-test-*' | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

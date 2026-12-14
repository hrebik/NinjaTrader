# Last L2Azimuth enable lines from all NT logs (read-only)
$d = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\log'
Get-ChildItem $d -Filter 'log.*.txt' | Where-Object { $_.Name -notmatch '\.en\.' } | Sort-Object LastWriteTime | ForEach-Object {
  Select-String -Path $_.FullName -Pattern "Enabling NinjaScript strategy 'L2Azimuth" -SimpleMatch } | Select-Object -Last 4 | ForEach-Object {
  $l = $_.Line; Write-Host ($l.Substring(0, [Math]::Min(600, $l.Length))); Write-Host '' }

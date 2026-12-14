# Where/how was L2Azimuth running? (read-only)
$d = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8'
$logs = Get-ChildItem (Join-Path $d 'log') -Filter '*.txt' | Sort-Object LastWriteTime -Descending | Select-Object -First 6
foreach ($l in $logs) {
  $m = Select-String -Path $l.FullName -Pattern 'Azimuth' -SimpleMatch
  if ($m) { Write-Host "== $($l.Name)  hits=$(@($m).Count)"; $m | Select-Object -Last 6 | ForEach-Object { $_.Line.Substring(0, [Math]::Min(230, $_.Line.Length)) } }
}
Write-Host '--- workspaces mentioning Azimuth / L2 ---'
Get-ChildItem (Join-Path $d 'workspaces') -Recurse -Filter *.xml | Where-Object { Select-String -Path $_.FullName -Pattern 'Azimuth' -SimpleMatch -Quiet } | ForEach-Object { "$($_.FullName)  $($_.LastWriteTime)" }
Write-Host '--- templates ---'
Get-ChildItem (Join-Path $d 'templates') -Recurse -Filter *.xml -ErrorAction SilentlyContinue | Where-Object { Select-String -Path $_.FullName -Pattern 'Azimuth' -SimpleMatch -Quiet } | ForEach-Object { "$($_.FullName)  $($_.LastWriteTime)" }

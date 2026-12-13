# Show the latest unhandled exceptions with stack traces from NinjaTrader trace files.
param([int]$N = 3, [int]$Ctx = 18)
$d = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\trace'
$files = Get-ChildItem $d -Filter 'trace.*.txt' | Sort-Object LastWriteTime | Select-Object -Last 2
foreach ($f in $files) {
  Write-Host "=== $($f.Name) $($f.LastWriteTime)" -ForegroundColor Cyan
  $hits = Select-String -Path $f.FullName -Pattern 'Unhandled exception','Destination array','Index was outside' -Context 0,$Ctx | Select-Object -Last $N
  foreach ($h in $hits) {
    Write-Host ($h.Line.Substring(0, [Math]::Min(220, $h.Line.Length))) -ForegroundColor Yellow
    foreach ($l in $h.Context.PostContext) { Write-Host ('   ' + $l.Substring(0, [Math]::Min(200, $l.Length))) }
  }
}

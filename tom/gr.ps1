# Grep today's NinjaTrader trace + log for a pattern (default: journal|TOMGrailTester|Exception), last N hits.
param([string]$P = 'journal|TOMGrailTester.*(fail|error|exception)|Exception', [int]$N = 25)
$root = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8'
$files = @(Get-ChildItem (Join-Path $root 'trace') -Filter 'trace.*.txt' | Sort-Object LastWriteTime | Select-Object -Last 1) +
         @(Get-ChildItem (Join-Path $root 'log') -Filter 'log.*.txt' | Where-Object { $_.Name -notlike '*.en.txt' } | Sort-Object LastWriteTime | Select-Object -Last 1)
foreach ($f in $files) {
  Write-Host "=== $($f.Name)" -ForegroundColor Cyan
  Select-String -Path $f.FullName -Pattern $P | Select-Object -Last $N | ForEach-Object { $_.Line.Substring(0, [Math]::Min(230, $_.Line.Length)) }
}
Write-Host "=== TOMJournal dir" -ForegroundColor Cyan
Get-ChildItem (Join-Path $root 'TOMJournal') | Format-Table Name, Length, LastWriteTime -AutoSize | Out-String -Width 200
Write-Host "=== strategy dll time" -ForegroundColor Cyan
Get-Item (Join-Path $root 'bin\Custom\NinjaTrader.Custom.dll') | Format-Table Name, Length, LastWriteTime -AutoSize | Out-String -Width 200

# Moves the current TOM journal aside so a new test run starts clean.
$d = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\TOMJournal'
$f = Join-Path $d 'tom-journal.csv'
if (Test-Path $f) { $n = Join-Path $d ('tom-journal-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.csv'); Move-Item $f $n; Write-Host "archived -> $n" } else { Write-Host 'no journal yet' }

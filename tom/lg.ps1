# Last NinjaTrader log lines about TOMGrailTester / rejected orders (today's log).
param([int]$N = 25)
$d = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\log'
$f = Get-ChildItem $d -Filter 'log.*.txt' | Where-Object { $_.Name -notlike '*.en.txt' } | Sort-Object LastWriteTime | Select-Object -Last 1
Write-Host $f.FullName
Select-String -Path $f.FullName -Pattern 'Rejected','Unable to submit','TOMGrailTester','Error' | Select-Object -Last $N | ForEach-Object { $_.Line.Substring(0, [Math]::Min(260, $_.Line.Length)) }

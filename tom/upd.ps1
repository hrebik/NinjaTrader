# Updates TOMGrailTester.cs on this PC (old copy -> .bak). Then compile in NinjaScript Editor.
$c = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\bin\Custom\Strategies\TOMGrailTester.cs'
Copy-Item $c "$c.bak" -Force
Invoke-WebRequest 'https://raw.githubusercontent.com/hrebik/NinjaTrader/34a7205576a000080e239ba85032956c97007bcb/Campervanseth/ADITRADYTOMETHOD-Lab/Strategies/TOMGrailTester.cs' -OutFile $c -UseBasicParsing
Write-Host "updated $c ($((Get-Item $c).Length) bytes)"; Select-String -Path $c -Pattern 'RecordExecution' | Select-Object -First 1 | ForEach-Object { Write-Host 'OK: RecordExecution present' }

# Updates TOMGrailTester.cs on this PC (old copy -> .bak). Then compile in NinjaScript Editor.
$c = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\bin\Custom\Strategies\TOMGrailTester.cs'
Copy-Item $c "$c.bak" -Force
Invoke-WebRequest 'https://raw.githubusercontent.com/hrebik/NinjaTrader/c4dfc108391c5bf5f6b63ce4c7d57c3643e69a02/Campervanseth/ADITRADYTOMETHOD-Lab/Strategies/TOMGrailTester.cs' -OutFile $c -UseBasicParsing
Write-Host "updated $c ($((Get-Item $c).Length) bytes)"; Select-String -Path $c -Pattern 'FinishTrade' | Select-Object -First 1 | ForEach-Object { Write-Host 'OK: FinishTrade present' }

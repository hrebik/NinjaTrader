# Updates TOMGrailTester.cs on this PC (old copy -> .bak). Then compile in NinjaScript Editor.
$c = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\bin\Custom\Strategies\TOMGrailTester.cs'
Copy-Item $c "$c.bak" -Force
Invoke-WebRequest 'https://raw.githubusercontent.com/hrebik/ninjatrader/451895ed4469832631e818e5f68139c58d6ec1c3/Campervanseth/ADITRADYTOMETHOD-Lab/Strategies/TOMGrailTester.cs' -OutFile $c -UseBasicParsing
Write-Host "updated $c ($((Get-Item $c).Length) bytes)"; Select-String -Path $c -Pattern 'sigRiskTicks' | Select-Object -First 1 | ForEach-Object { Write-Host 'OK: tick-offset stop/target present' }

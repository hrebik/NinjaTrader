# Updates TOMGrailTester.cs on this PC (old copy -> .bak). Then compile in NinjaScript Editor.
$c = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\bin\Custom\Strategies\TOMGrailTester.cs'
Copy-Item $c "$c.bak" -Force
Invoke-WebRequest 'https://raw.githubusercontent.com/hrebik/NinjaTrader/0f4ded940c5f16245fbe9afcdb65e8115a6d4889/Campervanseth/ADITRADYTOMETHOD-Lab/Strategies/TOMGrailTester.cs' -OutFile $c -UseBasicParsing
Write-Host "updated $c ($((Get-Item $c).Length) bytes)"; Select-String -Path $c -Pattern 'Variant \(0' | Select-Object -First 1 | ForEach-Object { Write-Host 'OK: Variant property present' }

# Updates TOMGrailTester.cs + ADITRADYTOMETHOD.cs on this PC (old copies -> .bak). Then compile in NinjaScript Editor.
$b = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\bin\Custom'
$u = 'https://raw.githubusercontent.com/hrebik/NinjaTrader/9da3dcc33f5a94ecd8f190341cba428e62aa88f8/Campervanseth/ADITRADYTOMETHOD-Lab'
foreach ($p in @('Strategies\TOMGrailTester.cs', 'Indicators\ADITRADYTOMETHOD.cs')) {
  $c = Join-Path $b $p
  if (Test-Path $c) { Copy-Item $c "$c.bak" -Force }
  Invoke-WebRequest ($u + '/' + ($p -replace '\\', '/')) -OutFile $c -UseBasicParsing
  Write-Host "updated $c ($((Get-Item $c).Length) bytes)"
}
if (Select-String -Path (Join-Path $b 'Strategies\TOMGrailTester.cs') -Pattern 'RizzySetupSignal' -Quiet) { Write-Host 'OK: tester has module sources' }
if (Select-String -Path (Join-Path $b 'Indicators\ADITRADYTOMETHOD.cs') -Pattern 'oRizSetup' -Quiet) { Write-Host 'OK: indicator exports module signals' }

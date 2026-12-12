# Installs ADITRADYTOMETHOD + TOMGrailTester + TOMJournal into NinjaTrader 8 (current user).
# Run in PowerShell:  irm https://raw.githubusercontent.com/hrebik/NinjaTrader/tom-method-lab/Campervanseth/ADITRADYTOMETHOD-Lab/install.ps1 | iex
$ErrorActionPreference = 'Stop'
$base = 'https://raw.githubusercontent.com/hrebik/NinjaTrader/tom-method-lab/Campervanseth/ADITRADYTOMETHOD-Lab'
$nt = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\bin\Custom'
if (-not (Test-Path $nt)) { throw "NinjaTrader 8 folder not found: $nt" }
$files = @('Indicators/ADITRADYTOMETHOD.cs','Indicators/TOMJournal.cs','Strategies/TOMGrailTester.cs')
foreach ($f in $files) {
  $dst = Join-Path $nt ($f -replace '/','\')
  if (Test-Path $dst) { Copy-Item $dst "$dst.bak" -Force }
  Invoke-WebRequest "$base/$f" -OutFile $dst -UseBasicParsing
  Write-Host "OK  $dst"
}
Write-Host "Done. In NinjaTrader: New > NinjaScript Editor > F5 (compile)."

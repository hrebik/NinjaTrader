# Installs ADITRADYTOMETHOD z4.1 (+ compat exports) + TOMGrailTester + TOMJournal into NinjaTrader 8.
# Backs up current files into Documents\NinjaTrader 8\tom-backup-<timestamp>\ first.
$ErrorActionPreference = 'Stop'
$base = 'https://raw.githubusercontent.com/hrebik/NinjaTrader/tom-method-lab/Campervanseth/ADITRADYTOMETHOD-Lab'
$root = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8'
$nt = Join-Path $root 'bin\Custom'
if (-not (Test-Path $nt)) { throw "NinjaTrader 8 folder not found: $nt" }
$bak = Join-Path $root ('tom-backup-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $bak | Out-Null
$files = @('Indicators/ADITRADYTOMETHOD.cs','Indicators/TOMJournal.cs','Strategies/TOMGrailTester.cs')
foreach ($f in $files) {
  $dst = Join-Path $nt ($f -replace '/','\')
  if (Test-Path $dst) { Copy-Item $dst (Join-Path $bak (Split-Path $dst -Leaf)) -Force }
  Invoke-WebRequest "$base/$f" -OutFile $dst -UseBasicParsing
  $h = (Get-FileHash $dst -Algorithm MD5).Hash
  Write-Host "OK  $dst  $h"
}
Write-Host "Backup: $bak"
Write-Host "Done. In NinjaTrader: New > NinjaScript Editor > F5 (compile)."

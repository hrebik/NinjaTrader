# Replaces mismatched NinjaTrader system (@) files in MarketAnalyzerColumns and SuperDomColumns
# with a set that does not use APIs missing in NT 8.1.8.4. Originals are MOVED to a backup folder (nothing deleted).
$ErrorActionPreference = 'Stop'
$nt  = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8'
$c   = Join-Path $nt 'bin\Custom'
$bk  = Join-Path $nt ('at-backup-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
foreach ($d in 'MarketAnalyzerColumns','SuperDomColumns') {
  New-Item -ItemType Directory -Force -Path (Join-Path $bk $d) | Out-Null
  $files = Get-ChildItem (Join-Path $c $d) -Filter '@*.cs'
  foreach ($f in $files) { Move-Item -LiteralPath $f.FullName -Destination (Join-Path $bk $d) }
  Write-Host "moved $($files.Count) files from $d"
}
$zip = Join-Path $env:TEMP 'at816.zip'
Invoke-WebRequest 'https://raw.githubusercontent.com/hrebik/NinjaTrader/tom-method-lab/tom/at816.zip' -OutFile $zip -UseBasicParsing
Expand-Archive $zip -DestinationPath $c -Force
foreach ($d in 'MarketAnalyzerColumns','SuperDomColumns') { Write-Host "$d now: $((Get-ChildItem (Join-Path $c $d) -Filter '@*.cs').Count) files" }
Write-Host "Backup: $bk"
Write-Host 'Done. Compile in NinjaScript Editor.'

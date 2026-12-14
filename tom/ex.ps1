# Exit-type breakdown per tag (PLAYBACK rows): counts and net USD per exit name; also risk_ticks sanity.
param([string]$Mode = 'PLAYBACK')
$d = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\TOMJournal'
$inv = [Globalization.CultureInfo]::InvariantCulture
$rows = Import-Csv (Join-Path $d 'tom-journal.csv') | Where-Object { $_.mode -eq $Mode }
Write-Host "rows: $(@($rows).Count)  last exit: $(($rows | Select-Object -Last 1).exit_time)"
$rows | Group-Object tag, exit_reason | Sort-Object Name | ForEach-Object {
  $n = ($_.Group | ForEach-Object { [double]::Parse($_.net_usd, $inv) } | Measure-Object -Sum).Sum
  '{0,-40} {1,5} {2,12:N0}' -f $_.Name, $_.Count, $n }
Write-Host '--- big losers (net < -1500) ---'
$rows | Where-Object { [double]::Parse($_.net_usd, $inv) -lt -1500 } | Select-Object -First 15 tag, entry_time, exit_time, side, entry, stop, target, exit, exit_reason, risk_ticks, net_usd | Format-Table -AutoSize | Out-String -Width 250

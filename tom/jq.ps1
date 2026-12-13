# Show journal rows for one tag (substring match), mode PLAYBACK by default.
param([string]$T = 'v01', [string]$Mode = 'PLAYBACK', [int]$N = 40, [switch]$Last)
$f = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\TOMJournal\tom-journal.csv'
$rows = Import-Csv $f | Where-Object { $_.tag -like "*$T*" -and (-not $Mode -or $_.mode -eq $Mode) }
Write-Host "rows: $(@($rows).Count)"
$rows | Group-Object exit_reason | ForEach-Object { Write-Host ("  exit {0}: {1}" -f $_.Name, $_.Count) }
$(if ($Last) { $rows | Select-Object -Last $N } else { $rows | Select-Object -First $N }) | Select-Object run_id, mode, side, qty, entry_time, exit_time, entry, exit, exit_reason, net_usd, risk_ticks | Format-Table -AutoSize | Out-String -Width 220

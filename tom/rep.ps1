# Summary of the TOM journal by instrument x tag x target R (net = after commission).
param([string]$File = '', [string]$Mode = 'PLAYBACK')
$d = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\TOMJournal'
if (-not $File) { $File = Join-Path $d 'tom-journal.csv' }
$rows = Import-Csv $File | Where-Object { -not $Mode -or $_.mode -eq $Mode }
Write-Host "rows: $(@($rows).Count) (mode=$Mode)"
$inv = [Globalization.CultureInfo]::InvariantCulture
$out = foreach ($g in ($rows | Group-Object instrument, tag, target_r, side)) {
  $t = $g.Group | Sort-Object exit_time
  $pnl = $t | ForEach-Object { [double]::Parse($_.net_usd, $inv) }
  $rs  = $t | Where-Object { $_.r -ne '' } | ForEach-Object { [double]::Parse($_.r, $inv) }
  $w = ($pnl | Where-Object { $_ -gt 0 }).Count; $n = $pnl.Count
  $gp = ($pnl | Where-Object { $_ -gt 0 } | Measure-Object -Sum).Sum; $gl = -($pnl | Where-Object { $_ -lt 0 } | Measure-Object -Sum).Sum
  $eq = 0; $pk = 0; $dd = 0; $ls = 0; $mls = 0
  foreach ($p in $pnl) { $eq += $p; if ($eq -gt $pk) { $pk = $eq }; if ($pk - $eq -gt $dd) { $dd = $pk - $eq }; if ($p -lt 0) { $ls++; if ($ls -gt $mls) { $mls = $ls } } else { $ls = 0 } }
  [pscustomobject]@{
    Instrument = $t[0].instrument; Tag = $t[0].tag; R = $t[0].target_r; Side = $t[0].side
    Trades = $n; WinRate = if ($n) { [math]::Round(100.0 * $w / $n, 1) } else { 0 }
    BreakEven = if ([double]::Parse($t[0].target_r, $inv) -gt 0) { [math]::Round(100.0 / (1 + [double]::Parse($t[0].target_r, $inv)), 1) } else { '' }
    Net = [math]::Round(($pnl | Measure-Object -Sum).Sum, 2)
    PF = if ($gl -gt 0) { [math]::Round($gp / $gl, 2) } else { '' }
    AvgR = if ($rs) { [math]::Round(($rs | Measure-Object -Average).Average, 3) } else { '' }
    MaxDD = [math]::Round($dd, 2); MaxLossStreak = $mls
    From = $t[0].entry_time; To = $t[-1].exit_time
  }
}
$out | Sort-Object Instrument, Side, R | Format-Table -AutoSize | Out-String -Width 220 | Tee-Object -FilePath (Join-Path $d 'report.txt')
$out | Export-Csv (Join-Path $d 'report.csv') -NoTypeInformation

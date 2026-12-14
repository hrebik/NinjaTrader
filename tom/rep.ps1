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
  # excursions in R (ticks / risk ticks): MFE = max unrealized profit, MAE = max unrealized loss during the trade
  $ex = @($t | Where-Object { $_.risk_ticks -ne '' -and [double]::Parse($_.risk_ticks, $inv) -gt 0 } | ForEach-Object {
    $rk = [double]::Parse($_.risk_ticks, $inv)
    [pscustomobject]@{ mfe = [double]::Parse($_.mfe_ticks, $inv) / $rk; mae = [double]::Parse($_.mae_ticks, $inv) / $rk; net = [double]::Parse($_.net_usd, $inv) } })
  $exw = @($ex | Where-Object { $_.net -gt 0 }); $exl = @($ex | Where-Object { $_.net -le 0 })
  $gp = ($pnl | Where-Object { $_ -gt 0 } | Measure-Object -Sum).Sum; $gl = -($pnl | Where-Object { $_ -lt 0 } | Measure-Object -Sum).Sum
  $eq = 0; $pk = 0; $dd = 0; $ls = 0; $mls = 0
  foreach ($p in $pnl) { $eq += $p; if ($eq -gt $pk) { $pk = $eq }; if ($pk - $eq -gt $dd) { $dd = $pk - $eq }; if ($p -lt 0) { $ls++; if ($ls -gt $mls) { $mls = $ls } } else { $ls = 0 } }
  [pscustomobject]@{
    Instrument = $t[0].instrument; Tag = $t[0].tag; R = $t[0].target_r; Side = $t[0].side
    Trades = $n; WinRate = if ($n) { [math]::Round(100.0 * $w / $n, 1) } else { 0 }
    BreakEven = if ([double]::Parse($t[0].target_r, $inv) -gt 0) { [math]::Round(100.0 / (1 + [double]::Parse($t[0].target_r, $inv)), 1) } else { '' }
    Net = [math]::Round(($pnl | Measure-Object -Sum).Sum, 2)
    # inverted (opposite side, same bracket levels swapped): gross flips sign, fees stay -> InvNet = -Net - 2*fees
    Fees = [math]::Round(($t | ForEach-Object { if ($_.fees_usd -ne '') { [double]::Parse($_.fees_usd, $inv) } else { 0 } } | Measure-Object -Sum).Sum, 2)
    PF = if ($gl -gt 0) { [math]::Round($gp / $gl, 2) } else { '' }
    AvgR = if ($rs) { [math]::Round(($rs | Measure-Object -Average).Average, 3) } else { '' }
    MaxDD = [math]::Round($dd, 2); MaxLossStreak = $mls
    MFE_R = $(if ($ex) { [math]::Round(($ex | Measure-Object mfe -Average).Average, 2) } else { '' })
    MAE_R = $(if ($ex) { [math]::Round(($ex | Measure-Object mae -Average).Average, 2) } else { '' })
    'MFE>=1R%' = $(if ($ex) { [math]::Round(100.0 * @($ex | Where-Object { $_.mfe -ge 1 }).Count / @($ex).Count, 1) } else { '' })
    'MFE>=2R%' = $(if ($ex) { [math]::Round(100.0 * @($ex | Where-Object { $_.mfe -ge 2 }).Count / @($ex).Count, 1) } else { '' })
    'LoserMFE>=1R%' = $(if ($exl) { [math]::Round(100.0 * @($exl | Where-Object { $_.mfe -ge 1 }).Count / @($exl).Count, 1) } else { '' })
    'WinnerMAE>=0.5R%' = $(if ($exw) { [math]::Round(100.0 * @($exw | Where-Object { $_.mae -ge 0.5 }).Count / @($exw).Count, 1) } else { '' })
    From = $t[0].entry_time; To = $t[-1].exit_time
  }
}
foreach ($o in $out) { $o | Add-Member InvNet ([math]::Round(-$o.Net - 2 * $o.Fees, 2)) }
$out | Sort-Object Instrument, Side, R | Format-Table Tag, Side, R, Trades, WinRate, Net, Fees, InvNet, PF, AvgR, MaxDD, MFE_R, MAE_R, 'MFE>=1R%', 'MFE>=2R%', 'LoserMFE>=1R%', 'WinnerMAE>=0.5R%' -AutoSize | Out-String -Width 260 | Tee-Object -FilePath (Join-Path $d 'report.txt')
$out | Export-Csv (Join-Path $d 'report.csv') -NoTypeInformation

# Where/how is L2Azimuth configured? (read-only)
$d = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8'
Get-ChildItem (Join-Path $d 'workspaces') -Filter *.xml | ForEach-Object {
  $t = Get-Content $_.FullName -Raw
  if ($t -match 'L2Azimuth') {
    Write-Host "== $($_.Name)  $($_.LastWriteTime)"
    [regex]::Matches($t, '<(AccountName|Account|InstrumentName|Instrument)>([^<]{1,60})</') | ForEach-Object { $_.Groups[1].Value + '=' + $_.Groups[2].Value } | Select-Object -Unique | Select-Object -First 15
    [regex]::Matches($t, 'L2Azimuth[^<"]{0,60}') | ForEach-Object { $_.Value } | Select-Object -Unique -First 5
  }
}
$st = Join-Path $d 'strategies'
if (Test-Path $st) { Get-ChildItem $st -Recurse -Filter *.xml | Where-Object { (Get-Content $_.FullName -Raw) -match 'L2Azimuth' } | ForEach-Object { Write-Host "strategy file: $($_.FullName) $($_.LastWriteTime)" } }
$log = Get-ChildItem (Join-Path $d 'log') -Filter 'log.*.txt' | Sort-Object LastWriteTime -Descending | Select-Object -First 3
foreach ($l in $log) { Select-String -Path $l.FullName -Pattern 'L2Azimuth.*(Enabl|account|Account|Started|Running)' | Select-Object -Last 5 | ForEach-Object { $_.Line.Substring(0, [Math]::Min(220, $_.Line.Length)) } }

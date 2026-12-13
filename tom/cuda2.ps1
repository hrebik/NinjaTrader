# GPU processes + Nemesis ONNX worker logs (read-only).
$ErrorActionPreference = 'SilentlyContinue'
Write-Host "== GPU compute processes" -ForegroundColor Cyan
& nvidia-smi --query-compute-apps=pid,name,used_memory --format=csv
& nvidia-smi --query-compute-apps=pid --format=csv,noheader | ForEach-Object { $p = Get-Process -Id ([int]$_.Trim()); if ($p) { "{0,7} {1,-28} {2}" -f $p.Id, $p.ProcessName, $p.Path } }
$rd = Join-Path $env:USERPROFILE 'Python projekt\L2Azimuth-Final\runtime-data'
foreach ($w in Get-ChildItem (Join-Path $rd 'onnx-worker') -Directory) {
  $logs = Get-ChildItem $w.FullName -Filter '*.log' | Sort-Object LastWriteTime
  Write-Host "== worker $($w.Name): $(@($logs).Count) logs, newest $(($logs | Select-Object -Last 1).LastWriteTime)" -ForegroundColor Cyan
  $logs | Select-Object -Last 40 | Select-String -Pattern 'worker-ready','worker-failed','provider','CUDA','fallback' | Select-Object -Last 6 | ForEach-Object { $_.Line.Substring(0, [Math]::Min(180, $_.Line.Length)) }
  Write-Host "   files: $((Get-ChildItem $w.FullName -Filter '*.exe' | ForEach-Object Name) -join ', ')"
}
$nt = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8'
Write-Host "== NT log: worker connected / HW lines" -ForegroundColor Cyan
$log = Get-ChildItem (Join-Path $nt 'log') -Filter 'log.*.txt' | Where-Object { $_.Name -notlike '*.en.txt' } | Sort-Object LastWriteTime | Select-Object -Last 4
Select-String -Path $log.FullName -Pattern 'worker connected','active=','CPU fallback','cuda','cudnn' | Select-Object -Last 8 | ForEach-Object { $_.Line.Substring(0, [Math]::Min(220, $_.Line.Length)) }

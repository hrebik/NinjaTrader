# Read-only check of Nemesis (L2Azimuth) CUDA prerequisites on this PC.
$ErrorActionPreference = 'SilentlyContinue'
Write-Host "== user: $env:USERNAME  machine: $env:COMPUTERNAME" -ForegroundColor Cyan
Write-Host "== nvidia-smi" -ForegroundColor Cyan
& nvidia-smi --query-gpu=name,driver_version,memory.total,memory.used,utilization.gpu --format=csv
& nvidia-smi | Select-String 'CUDA Version'
Write-Host "== nvcc / CUDA_PATH" -ForegroundColor Cyan
& where.exe nvcc; "CUDA_PATH=$env:CUDA_PATH"
Write-Host "== dotnet runtimes" -ForegroundColor Cyan
& dotnet --list-runtimes
$roots = @('C:\Users\renek\Python projekt\L2Azimuth-Final', "$env:USERPROFILE\Python projekt\L2Azimuth-Final")
foreach ($r in $roots) {
  Write-Host "== $r exists: $(Test-Path $r)" -ForegroundColor Cyan
  foreach ($s in 'runtime-data\onnx-runtime\win-x64-cuda','runtime-data\onnx-runtime\win-x64','runtime-data\onnx-worker-v12-audited\L2Azimuth.OnnxWorker.exe','runtime-data\L2AzimuthTransformer.onnx') {
    "   {0,-60} {1}" -f $s, (Test-Path (Join-Path $r $s)) }
}
Write-Host "== search L2Azimuth-Final folders (C:\Users, depth 4)" -ForegroundColor Cyan
Get-ChildItem C:\Users -Directory -Recurse -Depth 3 -Filter 'L2Azimuth-Final' | ForEach-Object FullName
$nt = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8'
Write-Host "== NT bin\Custom ORT files" -ForegroundColor Cyan
Get-ChildItem (Join-Path $nt 'bin\Custom') -File | Where-Object Name -match 'onnx|cudnn|cublas|cudart' | ForEach-Object { "{0,-40} {1,12} {2}" -f $_.Name, $_.Length, $_.VersionInfo.FileVersion }
Write-Host "== L2Azimuth.cs hardcoded roots" -ForegroundColor Cyan
Select-String -Path (Join-Path $nt 'bin\Custom\Strategies\L2Azimuth.cs') -Pattern 'const string (ProjectPersistenceRoot|OnnxRuntime\w*Root|OnnxWorkerRoot)' | ForEach-Object { "{0}: {1}" -f $_.LineNumber, $_.Line.Trim() }
Write-Host "== recent cuda worker logs" -ForegroundColor Cyan
foreach ($r in $roots) { Get-ChildItem (Join-Path $r 'runtime-data\onnx-worker-v12-audited') -Filter '*cuda*.log' | Sort-Object LastWriteTime | Select-Object -Last 2 | ForEach-Object { "-- $($_.FullName) $($_.LastWriteTime)"; Get-Content $_.FullName -Tail 3 } }
Write-Host "== NT log GPU/ONNX lines" -ForegroundColor Cyan
$log = Get-ChildItem (Join-Path $nt 'log') -Filter 'log.*.txt' | Where-Object { $_.Name -notlike '*.en.txt' } | Sort-Object LastWriteTime | Select-Object -Last 3
Select-String -Path $log.FullName -Pattern 'GPU_CUDA|CUDA|cudnn|Onnx|ONNX' | Select-Object -Last 12 | ForEach-Object { $_.Line.Substring(0, [Math]::Min(200, $_.Line.Length)) }

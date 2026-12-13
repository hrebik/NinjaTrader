# TOM TradingView lab — community TradingView MCP (iliaal/tradingview-mcp) as a file-driven CLI bridge.
# Run once in PowerShell on the PC that has TradingView Desktop:
#   irm https://raw.githubusercontent.com/hrebik/NinjaTrader/tom-method-lab/tom/tv.ps1 | iex
# What it does
#   1. checks Node.js (installs Node LTS via winget if missing)
#   2. downloads iliaal/tradingview-mcp into %USERPROFILE%\tom-tv-lab and runs npm install
#   3. downloads the TOM Grail Tester Pine script
#   4. launches TradingView Desktop with the Chrome DevTools port 9222 (local only)
#   5. waits for requests in Documents\NinjaTrader 8\TOMJournal\tv\cmd\*.json — each file is a JSON array of
#      arguments for the `tv` CLI only (e.g. ["symbol","CME_MINI:NQ1!"]); output goes to ...\tv\out\<name>.txt
#      No other commands can be run through this channel. Stop: create ...\tv\stop.txt or close the window.
$ErrorActionPreference = 'Stop'
$lab  = Join-Path $env:USERPROFILE 'tom-tv-lab'
$io   = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\TOMJournal\tv'
$cmdD = Join-Path $io 'cmd'; $outD = Join-Path $io 'out'
New-Item -ItemType Directory -Force -Path $lab, $cmdD, $outD | Out-Null
function Status($s) { $line = "$(Get-Date -Format s) $s"; Write-Host $line; Add-Content -Path (Join-Path $io 'status.log') -Value $line }

Status "start on $env:COMPUTERNAME"
# 1. Node
if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
  Status 'node missing - installing Node LTS via winget'
  winget install -e --id OpenJS.NodeJS.LTS --accept-source-agreements --accept-package-agreements | Out-Host
  $env:Path = [Environment]::GetEnvironmentVariable('Path','Machine') + ';' + [Environment]::GetEnvironmentVariable('Path','User')
}
Status ("node " + (node --version))

# 2. tradingview-mcp
$repo = (Get-ChildItem $lab -Directory -Filter 'tradingview-mcp-*' -ErrorAction SilentlyContinue | Select-Object -First 1).FullName
if (-not $repo -or -not (Test-Path (Join-Path $repo 'package.json'))) {
  Status 'downloading iliaal/tradingview-mcp'
  $zip = Join-Path $lab 'tvmcp.zip'
  $ok = $false
  foreach ($b in 'master','main') {
    try { Invoke-WebRequest "https://github.com/iliaal/tradingview-mcp/archive/refs/heads/$b.zip" -OutFile $zip -UseBasicParsing; $ok = $true; break } catch { Status "branch $b : $($_.Exception.Message)" }
  }
  if (-not $ok) { throw 'cannot download iliaal/tradingview-mcp' }
  Expand-Archive $zip -DestinationPath $lab -Force
  $repo = (Get-ChildItem $lab -Directory -Filter 'tradingview-mcp-*' | Select-Object -First 1).FullName
}
Push-Location $repo
if (-not (Test-Path 'node_modules')) { Status 'npm install'; npm install --no-audit --no-fund | Out-Host }
Pop-Location
$cli = Join-Path $repo 'src\cli\index.js'
function Tv { $ErrorActionPreference = 'Continue'; $o = (& node $cli @args 2>&1 | ForEach-Object { "$_" }) -join "`n"; return $o }

# 3. Pine script
$pine = Join-Path $lab 'TOM_Grail_Tester.pine'
Invoke-WebRequest 'https://raw.githubusercontent.com/hrebik/NinjaTrader/tom-method-lab/Campervanseth/ADITRADYTOMETHOD-Lab/pine/TOM_Grail_Tester.pine' -OutFile $pine -UseBasicParsing
Status "pine at $pine"

# 4. TradingView Desktop with CDP
$st = Tv status
if ($st -notmatch '"success"\s*:\s*true') {
  Status 'launching TradingView Desktop with --remote-debugging-port=9222'
  Tv launch | Set-Content (Join-Path $outD '_launch.txt')
  Start-Sleep 10
  if ((Tv status) -notmatch '"success"\s*:\s*true') {
    # Microsoft Store (MSIX) build: pass the flag through ELECTRON_EXTRA_LAUNCH_ARGS and start via AppsFolder
    $pkg = Get-AppxPackage *TradingView* | Select-Object -First 1
    if ($pkg) {
      Status "MSIX $($pkg.PackageFamilyName) - relaunching with the debug port"
      Get-Process TradingView -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
      Start-Sleep 2
      $appId = (Get-StartApps | Where-Object { $_.AppID -like "$($pkg.PackageFamilyName)!*" } | Select-Object -First 1).AppID
      if (-not $appId) { $appId = "$($pkg.PackageFamilyName)!TradingView.Desktop" }
      $flag = '--remote-debugging-port=9222'
      function WaitCdp { for ($i = 0; $i -lt 15; $i++) { Start-Sleep 3; if ((Tv status) -match '"success"\s*:\s*true') { return $true } }; return $false }
      $up = $false
      # a) App execution alias (passes arguments, unlike AppsFolder)
      $alias = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\TradingView.exe'
      if (Test-Path $alias) {
        Status "start via alias $alias"
        Start-Process -FilePath $alias -ArgumentList $flag
        $up = WaitCdp
      }
      # b) run the packaged exe inside its package context with the flag
      if (-not $up) {
        Get-Process TradingView -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep 2
        $exe = Join-Path $pkg.InstallLocation 'TradingView.exe'
        $appIdShort = ($appId -split '!')[-1]
        Status "start via Invoke-CommandInDesktopPackage ($appIdShort)"
        try { Invoke-CommandInDesktopPackage -PackageFamilyName $pkg.PackageFamilyName -AppId $appIdShort -Command $exe -Args $flag; $up = WaitCdp }
        catch { Status "Invoke-CommandInDesktopPackage failed: $($_.Exception.Message)" }
      }
      # c) last resort: environment variable + AppsFolder
      if (-not $up) {
        Get-Process TradingView -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep 2
        [Environment]::SetEnvironmentVariable('ELECTRON_EXTRA_LAUNCH_ARGS', $flag, 'User')
        Start-Process explorer.exe "shell:AppsFolder\$appId"
        $up = WaitCdp
        [Environment]::SetEnvironmentVariable('ELECTRON_EXTRA_LAUNCH_ARGS', $null, 'User')
      }
      Status ("CDP up: " + $up)
    } else { Status 'TradingView Desktop not found (neither classic nor MSIX)' }
  }
}
Tv status | Set-Content (Join-Path $outD '_status.txt')
Status 'ready - waiting for requests'

# 5. request loop
$idle = 0
while (-not (Test-Path (Join-Path $io 'stop.txt'))) {
  $files = Get-ChildItem $cmdD -Filter *.json -ErrorAction SilentlyContinue | Sort-Object Name
  if (-not $files) { Start-Sleep 2; $idle += 2; if ($idle -gt 43200) { Status 'idle 12h - exit'; break }; continue }
  $idle = 0
  foreach ($f in $files) {
    $name = [IO.Path]::GetFileNameWithoutExtension($f.Name)
    try {
      $args2 = @(Get-Content $f.FullName -Raw | ConvertFrom-Json)
      $args2 = $args2 | ForEach-Object { if ($_ -eq '{PINE}') { $pine } else { [string]$_ } }
      Status ("run $name : tv " + ($args2 -join ' '))
      $res = Tv @args2
    } catch { $res = "ERROR: $($_.Exception.Message)" }
    Set-Content -Path (Join-Path $outD "$name.txt") -Value $res -Encoding UTF8
    Remove-Item $f.FullName -Force -ErrorAction SilentlyContinue
  }
}
Status 'stopped'

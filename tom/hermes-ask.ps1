# Runs a one-shot Hermes query with the prompt from a file (avoids typing quotes over Chrome Remote Desktop).
param([string]$PromptFile = 'hermes-backtest-prompt.txt')
$p = Get-Content $PromptFile -Raw
New-Item -ItemType Directory -Force (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'hermes-reports') | Out-Null
hermes chat -q $p

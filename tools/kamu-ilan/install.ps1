# Installs the "RoTam Kamu Ilan" scheduled task for the current user.
# The key must match Ingest__Key on the API. It is stored encrypted for this Windows user.
# Remove with: Unregister-ScheduledTask -TaskName 'RoTam Kamu Ilan'
param([Security.SecureString]$Key)
$ErrorActionPreference = 'Stop'
$target = Join-Path $env:LOCALAPPDATA 'RoTam'
New-Item -ItemType Directory -Force $target | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'sync.ps1') $target -Force
$keyFile = Join-Path $target 'ingest.key'
if ($Key) { $Key | ConvertFrom-SecureString | Set-Content $keyFile }
elseif (-not (Test-Path $keyFile)) { throw 'Pass -Key on the first install.' }

$action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$target\sync.ps1`""
$triggers = '09:00', '13:00', '18:00' | ForEach-Object { New-ScheduledTaskTrigger -Daily -At $_ }
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -RunOnlyIfNetworkAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 15)
Register-ScheduledTask -TaskName 'RoTam Kamu Ilan' -Action $action -Trigger $triggers -Settings $settings -Description 'Kamu ilanlarini RoTam Kariyer sitesine gonderir.' -Force | Out-Null

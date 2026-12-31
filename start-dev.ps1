$ErrorActionPreference = 'Continue'
Write-Host "=== SouqCore Local Development Launcher ===" -ForegroundColor Green

# 0. Ensure Docker containers are running if docker is available
if (Get-Command docker -ErrorAction SilentlyContinue) {
    docker start souqcore-postgres souqcore-redis souqcore-seq 2>$null | Out-Null
}

# 1. Locate adb.exe (from PATH or default Android SDK path) and forward USB ports
$adbExe = (Get-Command adb -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1)
if (-not $adbExe) {
    $sdkAdb = Join-Path $env:LOCALAPPDATA 'Android\Sdk\platform-tools\adb.exe'
    if (Test-Path $sdkAdb) { $adbExe = $sdkAdb }
}

if ($adbExe) {
    $devices = (& $adbExe devices 2>$null | Select-String "\tdevice$")
    if ($devices) {
        & $adbExe reverse tcp:5265 tcp:5265 | Out-Null
        & $adbExe reverse tcp:5261 tcp:5261 | Out-Null
        Write-Host "[USB] ADB port forwarding active (localhost:5265 & localhost:5261)." -ForegroundColor Cyan
    } else {
        Write-Host "[USB] No Android USB device detected yet (Emulator or Wi-Fi will still work)." -ForegroundColor DarkGray
    }
}

# 2. Show Wi-Fi / LAN IPs for physical mobile connections
$ips = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
    Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } |
    Select-Object -ExpandProperty IPAddress
if ($ips) {
    Write-Host "[LAN] If connecting a phone over Wi-Fi, tap 'Server URL' in the app and enter:" -ForegroundColor Yellow
    foreach ($ip in $ips) {
        Write-Host "      http://$ip`:5265" -ForegroundColor White
    }
}

Write-Host "[API] Starting SouqCore.Server on http://0.0.0.0:5261 and http://0.0.0.0:5265 ..." -ForegroundColor Green
Write-Host "[DEV] API Docs (Scalar): http://localhost:5265/scalar/v1" -ForegroundColor DarkCyan
Write-Host "[DEV] Hangfire Jobs UI:  http://localhost:5265/hangfire" -ForegroundColor DarkCyan
Write-Host "[DEV] Seq Logs UI:       http://localhost:5342" -ForegroundColor DarkCyan
$env:ASPNETCORE_ENVIRONMENT = 'Development'
Set-Location (Join-Path $PSScriptRoot 'SouqCore.Server')
dotnet run --launch-profile http

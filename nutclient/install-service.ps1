# Install the UPS monitor as a Windows Service
#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\protect-service.ps1"

$serviceName = "NutUpsMonitor"
$displayName = "NUT UPS Monitor"
$description = "Monitors NUT UPS server and initiates graceful shutdown on power loss"
$executables = @(Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.exe')
if ($executables.Count -ne 1) { throw 'Expected one published application executable.' }
$binary = $executables[0]
$exePath = $binary.FullName

Assert-TrustedPath $PSScriptRoot
Assert-TrustedPath $exePath
Protect-ServiceConfig (Join-Path $PSScriptRoot ($binary.BaseName.ToLowerInvariant() + '.json'))
foreach ($path in 'C:\Scripts', 'C:\Scripts\graceful-shutdown.ps1') {
    if (Test-Path -LiteralPath $path) { Assert-TrustedPath $path }
}

# Stop and remove existing service if present
$existing = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host "Stopping existing service..."
    Stop-Service -Name $serviceName -Force -ErrorAction SilentlyContinue
    sc.exe delete $serviceName
    Start-Sleep -Seconds 2
}

# Create the service
Write-Host "Installing service..."
New-Service -Name $ServiceName -BinaryPathName ('"{0}"' -f $exePath) -StartupType Automatic -DisplayName $DisplayName | Out-Null
sc.exe description $serviceName "$description"
sc.exe failure $serviceName reset= 86400 actions= restart/10000/restart/30000/restart/60000

# Start it
Write-Host "Starting service..."
Start-Service -Name $serviceName

$svc = Get-Service -Name $serviceName
Write-Host "Service status: $($svc.Status)"
Write-Host ""
Write-Host "Manage with:"
Write-Host "  Start-Service $serviceName"
Write-Host "  Stop-Service $serviceName"
Write-Host "  Get-Service $serviceName"
Write-Host ""
Write-Host "See the application configuration for the log path."

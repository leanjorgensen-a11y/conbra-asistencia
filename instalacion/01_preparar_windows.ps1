<#
.SYNOPSIS
  Prepara un Windows Server 2025 recien instalado para el sistema Asistencia.
  Ejecutar UNA vez, en PowerShell como Administrador:
    powershell -ExecutionPolicy Bypass -File .\01_preparar_windows.ps1
.DESCRIPTION
  - Zona horaria Argentina (las fichadas se guardan en hora local del reloj).
  - Windows Update: descarga automatica, pero la instalacion y el reinicio los decide un administrador.
  - Plan de energia de alto rendimiento (sin suspension).
  - Carpetas C:\Asistencia\Conector, C:\Asistencia\Web y C:\Asistencia\Respaldos.
  - Regla de firewall para el panel web (puerto 5000, solo red de dominio/privada).
  No cambia la IP ni el nombre del equipo: eso se hace a mano (ver docs\instalacion_servidor.md).
#>
#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'

Write-Host '1/5 Zona horaria: Argentina Standard Time'
Set-TimeZone -Id 'Argentina Standard Time'

Write-Host '2/5 Windows Update: descargar y avisar (sin reinicio automatico)'
$au = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU'
New-Item -Path $au -Force | Out-Null
Set-ItemProperty -Path $au -Name AUOptions -Value 3 -Type DWord          # 3 = descargar y notificar
Set-ItemProperty -Path $au -Name NoAutoUpdate -Value 0 -Type DWord
Set-ItemProperty -Path $au -Name NoAutoRebootWithLoggedOnUsers -Value 1 -Type DWord

Write-Host '3/5 Plan de energia: alto rendimiento'
powercfg /setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c
powercfg /change standby-timeout-ac 0
powercfg /change hibernate-timeout-ac 0

Write-Host '4/5 Carpetas'
foreach ($c in 'C:\Asistencia\Conector', 'C:\Asistencia\Web', 'C:\Asistencia\Respaldos') {
    New-Item -ItemType Directory -Path $c -Force | Out-Null
}

Write-Host '5/5 Firewall: panel web en el puerto 5000 (red privada y de dominio)'
if (-not (Get-NetFirewallRule -Name 'Asistencia-Web' -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -Name 'Asistencia-Web' -DisplayName 'Asistencia - Panel web' `
        -Direction Inbound -Protocol TCP -LocalPort 5000 -Action Allow -Profile Domain, Private | Out-Null
}

Write-Host ''
Write-Host 'Listo. Hora actual del servidor:' (Get-Date -Format 'dd/MM/yyyy HH:mm:ss')
Write-Host 'Siguiente paso: instalar PostgreSQL 18 (docs\instalacion_servidor.md, paso 3).'

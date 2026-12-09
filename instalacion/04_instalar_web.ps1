<#
.SYNOPSIS
  Instala o actualiza el panel web (servicio Asistencia.Web, puerto 5000).
  Ejecutar en PowerShell como Administrador, desde la carpeta del paquete, DESPUES de 02_instalar_conector.ps1:
    powershell -ExecutionPolicy Bypass -File .\instalacion\04_instalar_web.ps1
.DESCRIPTION
  Toma la conexion a la base de la configuracion del conector (no vuelve a pedir la clave).
  La primera vez pide crear el usuario Administrador del panel.
  Despues se entra desde cualquier PC de la red con: http://NOMBRE-DEL-SERVIDOR:5000
#>
#Requires -RunAsAdministrator
param(
    [string]$Origen = (Join-Path $PSScriptRoot '..\Web'),
    [string]$Destino = 'C:\Asistencia\Web',
    # Para actualizar sin preguntas (por ejemplo, por SSH): no ofrece crear el Administrador.
    [switch]$SinPreguntas
)
$ErrorActionPreference = 'Stop'
$servicio = 'Asistencia.Web'
$cuenta = "NT SERVICE\$servicio"
$exe = Join-Path $Destino 'Asistencia.Web.exe'
$regServicio = "HKLM:\SYSTEM\CurrentControlSet\Services\$servicio"
$regConector = 'HKLM:\SYSTEM\CurrentControlSet\Services\Asistencia.Conector'

if (-not (Test-Path (Join-Path $Origen 'Asistencia.Web.exe'))) { throw "No se encontro Asistencia.Web.exe en $Origen" }
if ($exe -match ' ') { throw "La carpeta de destino no puede tener espacios: $Destino" }

# Conexion a la base: la misma que usa el conector.
$entornoConector = @((Get-ItemProperty -Path $regConector -Name Environment -ErrorAction SilentlyContinue).Environment)
$conexion = $entornoConector | Where-Object { $_ -like 'ConnectionStrings__Asistencia=*' } | Select-Object -First 1
if (-not $conexion) { throw 'Primero instalar el conector (02_instalar_conector.ps1): de ahi se toma la conexion a la base.' }

$existe = [bool](Get-Service -Name $servicio -ErrorAction SilentlyContinue)
if ($existe) {
    Write-Host 'Deteniendo el panel...'
    Stop-Service -Name $servicio -Force
    (Get-Service -Name $servicio).WaitForStatus('Stopped', '00:01:00')
}
New-Item -ItemType Directory -Path $Destino -Force | Out-Null
$conservar = Test-Path (Join-Path $Destino 'appsettings.json')
Write-Host "Copiando el panel a $Destino..."
Get-ChildItem -Path $Origen | Where-Object { -not ($conservar -and $_.Name -eq 'appsettings.json') } |
    Copy-Item -Destination $Destino -Recurse -Force

if (-not $existe) {
    sc.exe create $servicio binPath= $exe start= delayed-auto DisplayName= 'Asistencia - Panel web'
    if ($LASTEXITCODE -ne 0) { throw "sc.exe create fallo (codigo $LASTEXITCODE)." }
    sc.exe description $servicio 'Panel web del sistema Asistencia (puerto 5000).' | Out-Null
    sc.exe config $servicio obj= $cuenta
    if ($LASTEXITCODE -ne 0) { throw "sc.exe config obj fallo (codigo $LASTEXITCODE)." }
    sc.exe failure $servicio reset= 86400 actions= restart/60000/restart/120000/restart/300000 | Out-Null
}
New-ItemProperty -Path $regServicio -Name Environment -PropertyType MultiString -Value @($conexion) -Force | Out-Null
if (-not [Diagnostics.EventLog]::SourceExists($servicio)) { New-EventLog -LogName Application -Source $servicio }
icacls $Destino /grant "${cuenta}:(OI)(CI)RX" /T /Q | Out-Null
# Llaves de cifrado compartidas con el conector.
$claves = 'C:\Asistencia\Claves'
New-Item -ItemType Directory -Path $claves -Force | Out-Null
icacls $claves /grant "${cuenta}:(OI)(CI)M" /Q | Out-Null

# Primer administrador del panel (solo si todavia no hay ninguno, o si se pide).
$crear = if ($SinPreguntas) { 'N' } else { Read-Host 'Crear o restablecer un usuario Administrador del panel? (S/N)' }
if ($crear -match '^[sS]') {
    $env:ConnectionStrings__Asistencia = $conexion.Substring('ConnectionStrings__Asistencia='.Length)
    & $exe --crear-admin
    Remove-Item Env:\ConnectionStrings__Asistencia
}

Start-Service -Name $servicio
Start-Sleep -Seconds 5
Get-Service -Name $servicio | Format-Table -AutoSize Name, Status, StartType
Write-Host "Panel disponible en: http://$($env:COMPUTERNAME):5000"

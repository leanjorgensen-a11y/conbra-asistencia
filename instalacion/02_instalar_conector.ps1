<#
.SYNOPSIS
  Instala o actualiza el servicio Asistencia.Conector.
  Ejecutar en PowerShell como Administrador, desde la carpeta del paquete:
    powershell -ExecutionPolicy Bypass -File .\instalacion\02_instalar_conector.ps1
.DESCRIPTION
  Primera vez: pide las claves, crea las tablas (--migrar), registra el servicio y lo inicia.
  Actualizacion: detiene el servicio, reemplaza los programas (conserva appsettings.json),
  aplica migraciones nuevas y lo vuelve a iniciar.
  Las claves NO quedan en archivos: se guardan en la configuracion del servicio en el registro,
  que solo pueden leer los administradores.
#>
#Requires -RunAsAdministrator
param(
    [string]$Origen = (Join-Path $PSScriptRoot '..\Conector'),
    [string]$Destino = 'C:\Asistencia\Conector',
    [string]$CarpetaLector = 'C:\Lector_HF19N',
    [string]$ServidorCronos = '192.168.0.102'
)
$ErrorActionPreference = 'Stop'
$servicio = 'Asistencia.Conector'
$cuenta = "NT SERVICE\$servicio"
$exe = Join-Path $Destino 'Asistencia.Conector.exe'
$regServicio = "HKLM:\SYSTEM\CurrentControlSet\Services\$servicio"

function Leer-Clave([string]$texto) {
    $s = Read-Host -Prompt $texto -AsSecureString
    $b = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)
    try { [Runtime.InteropServices.Marshal]::PtrToStringBSTR($b) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($b) }
}

if (-not (Test-Path (Join-Path $Origen 'Asistencia.Conector.exe'))) {
    throw "No se encontro Asistencia.Conector.exe en $Origen"
}
$existe = [bool](Get-Service -Name $servicio -ErrorAction SilentlyContinue)

# 1. Copiar programas
if ($existe) {
    Write-Host 'Deteniendo el servicio...'
    Stop-Service -Name $servicio -Force
    (Get-Service -Name $servicio).WaitForStatus('Stopped', '00:01:00')
}
New-Item -ItemType Directory -Path $Destino -Force | Out-Null
$conservar = Test-Path (Join-Path $Destino 'appsettings.json')
Write-Host "Copiando programas a $Destino..."
Get-ChildItem -Path $Origen | Where-Object { -not ($conservar -and $_.Name -eq 'appsettings.json') } |
    Copy-Item -Destination $Destino -Recurse -Force
if ($conservar) { Write-Host 'Se conservo el appsettings.json existente.' }

# 2. Claves y cadenas de conexion (solo la primera vez, o si faltan)
$entorno = @()
if (Test-Path $regServicio) {
    $actual = (Get-ItemProperty -Path $regServicio -Name Environment -ErrorAction SilentlyContinue).Environment
    if ($actual) { $entorno = @($actual) }
}
if ($entorno.Count -eq 0) {
    Write-Host ''
    Write-Host 'Configuracion inicial de claves (no se muestran al escribir).'
    $claveApp = Leer-Clave 'Clave del usuario asistencia_app de PostgreSQL'
    $claveCronos = Leer-Clave "Clave del usuario cronos_lectura en Cronos ($ServidorCronos) (Enter si no se usa)"
    $claveReloj = Leer-Clave 'Clave numerica de comunicacion del reloj (Enter si la descarga automatica no se usa)'
    $entorno = @("ConnectionStrings__Asistencia=Host=localhost;Port=5432;Database=asistencia;Username=asistencia_app;Password=$claveApp")
    if ($claveCronos) {
        $entorno += "ConnectionStrings__CronosLectura=Host=$ServidorCronos;Port=5432;Database=CRONOSXXI;Username=cronos_lectura;Password=$claveCronos"
    }
    if ($claveReloj) { $entorno += "Conector__Lector__Clave=$claveReloj" }
}

# 3. Crear / actualizar tablas con el usuario duenio
Write-Host ''
# Si el respaldo diario ya esta registrado, la clave esta en su pgpass (solo Administradores y SYSTEM lo leen):
# asi una actualizacion no la vuelve a pedir.
$pgpass = 'C:\Asistencia\Respaldos\pgpass.conf'
$linea = if (Test-Path $pgpass) { Get-Content $pgpass | Where-Object { $_ -like 'localhost:5432:asistencia:asistencia_admin:*' } | Select-Object -First 1 }
if ($linea) {
    $claveAdmin = $linea.Substring('localhost:5432:asistencia:asistencia_admin:'.Length)
    Write-Host 'Clave de asistencia_admin tomada del respaldo diario.'
} else {
    $claveAdmin = Leer-Clave 'Clave del usuario asistencia_admin (para crear/actualizar tablas)'
}
$env:ConnectionStrings__Asistencia = "Host=localhost;Port=5432;Database=asistencia;Username=asistencia_admin;Password=$claveAdmin"
& $exe --migrar
$codigo = $LASTEXITCODE
Remove-Item Env:\ConnectionStrings__Asistencia
if ($codigo -ne 0) { throw "La migracion fallo (codigo $codigo). El servicio no se inicio." }

# 4. Registrar el servicio
if (-not $existe) {
    Write-Host 'Registrando el servicio...'
    # La ruta no lleva espacios: no hace falta entrecomillarla para sc.exe.
    if ($exe -match ' ') { throw "La carpeta de destino no puede tener espacios: $Destino" }
    sc.exe create $servicio binPath= $exe start= delayed-auto DisplayName= 'Asistencia - Conector de relojes y Cronos'
    if ($LASTEXITCODE -ne 0) { throw "sc.exe create fallo (codigo $LASTEXITCODE)." }
    sc.exe description $servicio 'Descarga fichadas, importa CSV y sincroniza con Cronos. Sistema Asistencia.' | Out-Null
    # Cuenta virtual del servicio: sin clave y con permisos minimos (no corre como SYSTEM).
    sc.exe config $servicio obj= $cuenta
    if ($LASTEXITCODE -ne 0) { throw "sc.exe config obj fallo (codigo $LASTEXITCODE)." }
    # Si se cae, se reinicia a los 1, 2 y 5 minutos.
    sc.exe failure $servicio reset= 86400 actions= restart/60000/restart/120000/restart/300000 | Out-Null
}
New-ItemProperty -Path $regServicio -Name Environment -PropertyType MultiString -Value $entorno -Force | Out-Null

# Origen para el Visor de eventos (la cuenta del servicio no puede crearlo por si misma).
if (-not [Diagnostics.EventLog]::SourceExists($servicio)) {
    New-EventLog -LogName Application -Source $servicio
}

# 5. Permisos: la cuenta del servicio lee sus programas y escribe en la carpeta del lector.
icacls $Destino /grant "${cuenta}:(OI)(CI)RX" /T /Q | Out-Null
# Llaves de cifrado compartidas con el panel (claves de relojes y de correo guardadas en la base).
$claves = 'C:\Asistencia\Claves'
New-Item -ItemType Directory -Path $claves -Force | Out-Null
icacls $claves /grant "${cuenta}:(OI)(CI)M" /Q | Out-Null
if (Test-Path $CarpetaLector) {
    icacls $CarpetaLector /grant "${cuenta}:(OI)(CI)M" /T /Q | Out-Null
} else {
    Write-Warning "No existe $CarpetaLector. Copiar el lector y volver a ejecutar este script para dar permisos."
}

# 6. Iniciar
Start-Service -Name $servicio
Start-Sleep -Seconds 5
Get-Service -Name $servicio | Format-Table -AutoSize Name, Status, StartType
Write-Host 'Mensajes del servicio: Visor de eventos > Registros de Windows > Aplicacion (origen Asistencia.Conector).'

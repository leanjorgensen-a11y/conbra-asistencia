<#
.SYNOPSIS
  Respaldo de la base asistencia con pg_dump.
    Configurar (una vez, como Administrador):
      powershell -ExecutionPolicy Bypass -File .\03_respaldo.ps1 -Registrar
    Respaldo manual en cualquier momento:
      powershell -ExecutionPolicy Bypass -File C:\Asistencia\Respaldos\03_respaldo.ps1
    Copia a un NAS (una vez, como Administrador, en la consola del servidor: pide usuario y clave del NAS):
      powershell -ExecutionPolicy Bypass -File C:\Asistencia\Respaldos\03_respaldo.ps1 -RegistrarNas \\192.168.0.97\RRHHOpe
.DESCRIPTION
  -Registrar guarda la clave de asistencia_admin en un archivo pgpass que solo pueden leer
  SYSTEM y los administradores, copia este script a la carpeta de respaldos y crea una tarea
  programada diaria (13:00, 19:00 y 23:00). Cada respaldo es un archivo .backup (formato custom de pg_dump);
  se borran los de mas de DiasRetencion dias. Restaurar: ver docs\instalacion_servidor.md.
  Con -RegistrarNas, cada respaldo ademas se copia a <ruta>\Asis_Respaldos en el NAS (se borran alli los de mas de
  DiasRetencionNas dias). La tarea corre como SYSTEM, que no ve las unidades con letra: se conecta a la ruta de red con el
  usuario del NAS. La clave del NAS queda cifrada con DPAPI del equipo en nas.cred (solo SYSTEM y Administradores) y nunca
  se muestra. El resultado de la copia queda en respaldo.log. Sin NAS registrado, el respaldo queda solo en este disco.
#>
param(
    [switch]$Registrar,
    [string]$Carpeta = 'C:\Asistencia\Respaldos',
    [int]$DiasRetencion = 30,
    [string[]]$Hora = @('13:00', '19:00', '23:00'),
    [string]$RegistrarNas,
    [int]$DiasRetencionNas = 90
)
$ErrorActionPreference = 'Stop'
$pgpass = Join-Path $Carpeta 'pgpass.conf'
$nasConfig = Join-Path $Carpeta 'nas.json'
$nasClave = Join-Path $Carpeta 'nas.cred'
$registro = Join-Path $Carpeta 'respaldo.log'
function Anotar([string]$texto) { "{0:yyyy-MM-dd HH:mm}  {1}" -f (Get-Date), $texto | Add-Content $registro -Encoding UTF8; Write-Host $texto }
Add-Type -AssemblyName System.Security
function Restringir([string]$archivo) {
    # Solo SYSTEM (S-1-5-18) y Administradores (S-1-5-32-544), sin depender del idioma de Windows.
    icacls $archivo /inheritance:r /grant:r '*S-1-5-18:F' '*S-1-5-32-544:F' /Q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "No se pudieron restringir los permisos de $archivo." }
}

$pgDump = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\pg_dump.exe' -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | Select-Object -First 1
if (-not $pgDump) { throw 'No se encontro pg_dump.exe. Instalar PostgreSQL 18 primero.' }

if ($Registrar) {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Ejecutar como Administrador para registrar la tarea.'
    }
    New-Item -ItemType Directory -Path $Carpeta -Force | Out-Null
    $s = Read-Host -Prompt 'Clave del usuario asistencia_admin' -AsSecureString
    $b = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)
    try { $clave = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($b) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($b) }
    Set-Content -Path $pgpass -Value "localhost:5432:asistencia:asistencia_admin:$clave" -Encoding ASCII
    # Solo SYSTEM (S-1-5-18) y Administradores (S-1-5-32-544), sin depender del idioma de Windows.
    icacls $pgpass /inheritance:r /grant:r '*S-1-5-18:F' '*S-1-5-32-544:F' /Q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'No se pudieron restringir los permisos de pgpass.conf.' }

    $script = Join-Path $Carpeta '03_respaldo.ps1'
    if ($PSCommandPath -ne $script) { Copy-Item -Path $PSCommandPath -Destination $script -Force }
    $accion = New-ScheduledTaskAction -Execute 'powershell.exe' `
        -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$script`" -Carpeta `"$Carpeta`" -DiasRetencion $DiasRetencion"
    $disparador = $Hora | ForEach-Object { New-ScheduledTaskTrigger -Daily -At $_ }
    $cuenta = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
    Register-ScheduledTask -TaskName 'Asistencia - Respaldo diario' -Action $accion -Trigger $disparador `
        -Principal $cuenta -Force | Out-Null
    Write-Host "Tarea 'Asistencia - Respaldo diario' registrada a las $($Hora -join ', '). Haciendo un primer respaldo de prueba..."
}

if ($RegistrarNas) {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Ejecutar como Administrador.' }
    if ($RegistrarNas -notmatch '^\\\\[^\\]+\\[^\\]+') { throw 'La ruta del NAS va como \\servidor\carpeta (sin letra de unidad).' }
    $usuarioNas = Read-Host -Prompt "Usuario del NAS para $RegistrarNas (ejemplo: ASIS\OPE.RRHH)"
    $s = Read-Host -Prompt 'Clave de ese usuario' -AsSecureString
    $b = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($s)
    try { $plano = [Text.Encoding]::UTF8.GetBytes([Runtime.InteropServices.Marshal]::PtrToStringBSTR($b)) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($b) }
    # DPAPI del equipo: la puede descifrar SYSTEM (la tarea) y nadie fuera de este servidor.
    $cifrado = [Security.Cryptography.ProtectedData]::Protect($plano, $null, [Security.Cryptography.DataProtectionScope]::LocalMachine)
    [Array]::Clear($plano, 0, $plano.Length)
    [IO.File]::WriteAllBytes($nasClave, $cifrado); Restringir $nasClave
    @{ Ruta = $RegistrarNas.TrimEnd('\'); Usuario = $usuarioNas } | ConvertTo-Json | Set-Content $nasConfig -Encoding UTF8; Restringir $nasConfig
    Write-Host "NAS registrado: $RegistrarNas. Haciendo un respaldo de prueba con copia al NAS..."
}

$archivo = Join-Path $Carpeta ("asistencia_{0:yyyyMMdd_HHmm}.backup" -f (Get-Date))
$comienzo = Get-Date
$env:PGPASSFILE = $pgpass
& $pgDump.FullName -h localhost -p 5432 -U asistencia_admin -d asistencia -Fc -f $archivo
if ($LASTEXITCODE -ne 0) { throw "pg_dump fallo (codigo $LASTEXITCODE)." }
Write-Host ("Respaldo: {0} ({1:N1} MB)" -f $archivo, ((Get-Item $archivo).Length / 1MB))

Get-ChildItem -Path $Carpeta -Filter 'asistencia_*.backup' |
    Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$DiasRetencion) } |
    Remove-Item -Force

# Copia al NAS (si esta registrado). Un fallo aca no invalida el respaldo local: queda anotado y la tarea termina con error.
$nasOk = 'NULL'; $enNas = 'NULL'; $mensaje = $null
if (Test-Path $nasConfig) {
    $nas = Get-Content $nasConfig -Raw | ConvertFrom-Json
    $destino = "$($nas.Ruta)\Asis_Respaldos"
    $unidad = $null
    try {
        $plano = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($nasClave), $null, [Security.Cryptography.DataProtectionScope]::LocalMachine)
        $segura = ConvertTo-SecureString ([Text.Encoding]::UTF8.GetString($plano)) -AsPlainText -Force
        [Array]::Clear($plano, 0, $plano.Length)
        $credencial = New-Object Management.Automation.PSCredential($nas.Usuario, $segura)
        $unidad = New-PSDrive -Name AsisNas -PSProvider FileSystem -Root $nas.Ruta -Credential $credencial -ErrorAction Stop
        New-Item -ItemType Directory -Path 'AsisNas:\Asis_Respaldos' -Force | Out-Null
        Copy-Item $archivo 'AsisNas:\Asis_Respaldos\' -Force
        $copia = Get-Item ("AsisNas:\Asis_Respaldos\" + (Split-Path $archivo -Leaf))
        if ($copia.Length -ne (Get-Item $archivo).Length) { throw 'La copia en el NAS no tiene el mismo tamano que el respaldo.' }
        Get-ChildItem 'AsisNas:\Asis_Respaldos' -Filter 'asistencia_*.backup' |
            Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$DiasRetencionNas) } | Remove-Item -Force
        $cantidad = @(Get-ChildItem 'AsisNas:\Asis_Respaldos' -Filter 'asistencia_*.backup').Count
        Anotar ("NAS OK: {0} copiado a {1} ({2} respaldos en el NAS)." -f (Split-Path $archivo -Leaf), $destino, $cantidad)
        $nasOk = 'true'; $enNas = $cantidad
    }
    catch { $mensaje = "No se pudo copiar a $destino. $($_.Exception.Message)"; Anotar "NAS ERROR: $mensaje"; $nasOk = 'false' }
    finally { if ($unidad) { Remove-PSDrive AsisNas -ErrorAction SilentlyContinue } }
}

# Se anota en la base para que el panel (Estado del sistema) lo muestre: el panel no ve esta carpeta ni el NAS.
$psql = Join-Path (Split-Path $pgDump.FullName) 'psql.exe'
$enServidor = @(Get-ChildItem -Path $Carpeta -Filter 'asistencia_*.backup').Count
$texto = if ($mensaje) { "'" + ($mensaje -replace "'", "''").Substring(0, [Math]::Min(500, $mensaje.Length)) + "'" } else { 'NULL' }
$sql = "INSERT INTO respaldos (fecha, archivo, bytes, segundos, en_servidor, nas_ok, en_nas, mensaje) VALUES (now()::timestamp(0), " +
    "'$(Split-Path $archivo -Leaf)', $((Get-Item $archivo).Length), $([int]((Get-Date) - $comienzo).TotalSeconds), $enServidor, $nasOk, $enNas, $texto)"
& $psql -h localhost -p 5432 -U asistencia_admin -d asistencia -q -c $sql
if ($LASTEXITCODE -ne 0) { Anotar 'No se pudo anotar el respaldo en la base (la tabla respaldos se crea al actualizar Asis).' }
if ($nasOk -eq 'false') { throw "Respaldo local hecho, pero fallo la copia al NAS: $mensaje" }

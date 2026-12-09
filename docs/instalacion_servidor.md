# Instalación del servidor Asistencia (Windows Server 2025)

Guía para instalar el servidor desde cero. Tiempo estimado: 2 a 3 horas, la mayor parte en
la instalación de Windows y sus actualizaciones.

## Qué va a quedar instalado

```
Servidor ASISTENCIA (Windows Server 2025 Standard, con escritorio)
├─ PostgreSQL 18 ............ base "asistencia" (fichadas, empleados, horarios)
├─ C:\Lector_HF19N .......... lector del reloj (programa x86 + librerías del fabricante)
├─ C:\Asistencia\Conector ... servicio: descarga relojes, importa CSV, sincroniza con Cronos
├─ C:\Asistencia\Web ........ panel web (próxima etapa)
└─ C:\Asistencia\Respaldos .. respaldo diario de la base
```

Cronos sigue funcionando igual en su servidor (192.168.0.102). Este servidor solo lo **lee**.

## Equipo recomendado

| | Mínimo | Recomendado |
|---|---|---|
| Procesador | 2 núcleos | 4 núcleos |
| Memoria | 4 GB | 8 GB |
| Disco | 80 GB | 120 GB o más, **SSD** |
| Red | IP fija, con acceso a la red de los relojes y a Cronos | |

La base completa, con todo el historial desde 2022, ocupa alrededor de 500 MB.

---

## Paso 1: instalar Windows Server 2025

1. Instalar **Windows Server 2025 Standard (Experiencia de escritorio)**.
   No elegir la opción sin "Experiencia de escritorio", porque no tiene interfaz gráfica.
2. Clave de Administrador: guardarla en un lugar seguro.
3. **Nombre del equipo**: Configuración → Sistema → Información → Cambiar el nombre de este equipo.
   En Conbra: `Asis`. Reiniciar.
4. **IP fija**: Panel de control → Centro de redes → Cambiar configuración del adaptador →
   Propiedades → IPv4. En Conbra: **192.168.0.11** (antes de fijarla, `ping 192.168.0.11` no debe responder),
   con la puerta de enlace y los DNS que usa el resto de las PC.
5. **Comprobar la red**. En PowerShell:
   ```
   Test-NetConnection 192.168.1.220 -Port 5005   # reloj Administración
   Test-NetConnection 192.168.0.102 -Port 5432   # Cronos
   ```
   Las dos deben responder `TcpTestSucceeded : True`.
6. **Windows Update**: instalar todas las actualizaciones y reiniciar hasta que no quede ninguna.

## Paso 2: preparar Windows

1. Copiar el paquete `Asistencia_AAAAMMDD_HHMM.zip` al servidor y descomprimirlo, por ejemplo
   en `C:\Instalacion\Asistencia`.
2. Abrir **PowerShell como Administrador** (clic derecho → Ejecutar como administrador):
   ```
   cd C:\Instalacion\Asistencia\Asistencia_AAAAMMDD_HHMM
   powershell -ExecutionPolicy Bypass -File .\instalacion\01_preparar_windows.ps1
   ```
   El script configura:
   - la zona horaria de Argentina;
   - Windows Update para que descargue solo, pero **sin reinicios automáticos**;
   - el modo de energía sin suspensión;
   - las carpetas del sistema;
   - el firewall para el panel web.

## Paso 3: instalar PostgreSQL 18

1. Descargar el instalador de Windows x86-64 de PostgreSQL 18 desde
   https://www.enterprisedb.com/downloads/postgres-postgresql-downloads
2. Ejecutarlo con las opciones por defecto, salvo:
   - Componentes: **PostgreSQL Server**, **pgAdmin 4** y **Command Line Tools**.
     Destildar **Stack Builder**.
   - Clave del usuario `postgres`: elegir una y **guardarla**.
   - Puerto: **5432**.
3. Crear la base y sus usuarios:
   1. Abrir `db\01_crear_base.sql` (dentro de la carpeta del paquete) con el Bloc de notas.
   2. Reemplazar `CAMBIAR_ADMIN` y `CAMBIAR_APP` por dos claves distintas y **guardarlas**.
   3. Ejecutarlo con `psql` en una consola nueva. pgAdmin **no** sirve para este script porque usa `\connect`.
      ```
      "C:\Program Files\PostgreSQL\18\bin\psql.exe" -U postgres -f .\db\01_crear_base.sql
      ```
      Pide la clave de `postgres`. Si termina sin errores, queda creada la base `asistencia`.

Por defecto PostgreSQL solo acepta conexiones de la misma máquina. Así se recomienda, porque el
conector y el panel corren en este servidor. Para consultar la base con pgAdmin desde otra PC,
agregar una línea en `pg_hba.conf` solo para esa PC.

## Paso 4: copiar el lector del reloj

1. Copiar la carpeta completa `C:\Lector_HF19N` desde la PC donde ya funciona a
   `C:\Lector_HF19N` del servidor. La subcarpeta `sdk` tiene que incluir las tres librerías:
   `SBXPCDLL.dll`, `SBPCCOMM.dll` y `GEN_FONT.dll`.
2. Ejecutar `03_Recompilar.cmd`. Esto incorpora el cambio que permite descargar sin escribir
   la clave a mano, y al final ejecuta las pruebas internas del lector.
3. Ejecutar `01_Probar_conexion.cmd` y escribir la clave del reloj.
   Debe terminar con `PRUEBA DE CONSULTA CORRECTA`.

> Si falla porque falta alguna librería, copiar desde `C:\CRONOS\CronosXXI` de la PC con Cronos
> la que indique el diagnóstico, dentro de `C:\Lector_HF19N\sdk`.

## Paso 5: permitir que el servidor lea Cronos

En el **servidor de Cronos** (192.168.0.102):

1. Agregar al final de `pg_hba.conf` (su ubicación se ve en pgAdmin con `SHOW hba_file;`):
   ```
   host    CRONOSXXI    cronos_lectura    192.168.0.11/32    md5
   ```
2. En pgAdmin, sobre Cronos: `SELECT pg_reload_conf();`. No corta a Cronos.

El usuario `cronos_lectura` ya existe (se creó con `db\02_usuario_lectura_cronos.sql`).

## Paso 6: instalar el conector

En PowerShell como Administrador, desde la carpeta del paquete:
```
powershell -ExecutionPolicy Bypass -File .\instalacion\02_instalar_conector.ps1
```
El script pide:

| Pregunta | Qué escribir |
|---|---|
| Clave de `asistencia_app` | La que se puso en el paso 3 |
| Clave de `cronos_lectura` | La del usuario de lectura de Cronos |
| Clave del reloj | La clave numérica de comunicación; Enter para dejarla para después |
| Clave de `asistencia_admin` | La del paso 3; se usa para crear las tablas |

Las claves no quedan en archivos: se guardan en la configuración del servicio, que solo pueden
leer los administradores.

El script crea las tablas, registra el servicio **Asistencia.Conector** y lo inicia. El servicio:
- **arranca solo** con Windows;
- **se reinicia solo** si se cae;
- corre con una cuenta propia de permisos mínimos.

**Carga inicial automática**: en el primer minuto el servicio trae de Cronos:
- los relojes, el padrón, los horarios, los feriados y las novedades;
- las 704 mil fichadas del historial;
- además, importa los CSV que encuentre en `C:\Lector_HF19N\salida`.

## Paso 7: verificar

1. **Visor de eventos** → Registros de Windows → Aplicación, origen `Asistencia.Conector`.
   Deben aparecer los mensajes `Cronos sincronizado` y `Fichadas de Cronos`.
2. En **pgAdmin** del servidor, sobre la base `asistencia`:
   ```sql
   SELECT (SELECT count(*) FROM relojes)           AS relojes,
          (SELECT count(*) FROM empleados)         AS empleados,
          (SELECT count(*) FROM fichadas_cronos)   AS fichadas_cronos,
          (SELECT count(*) FROM fichadas_originales) AS fichadas_reloj;
   ```
   Los valores esperados son 8 relojes, unos 587 empleados y más de 704 mil fichadas de Cronos.

## Paso 8: respaldo diario

En PowerShell como Administrador:
```
powershell -ExecutionPolicy Bypass -File .\instalacion\03_respaldo.ps1 -Registrar
```
Pide la clave de `asistencia_admin`, crea la tarea programada **Asistencia - Respaldo diario**
(todos los días a las 13:00, 19:00 y 23:00) y hace un primer respaldo de prueba en `C:\Asistencia\Respaldos`.
Se conservan 30 días.

> **Importante:** un respaldo que está en el mismo disco no protege si se rompe el disco.
> Copiar periódicamente `C:\Asistencia\Respaldos` a otro equipo, un NAS o un disco externo.

**Restaurar un respaldo** sobre una base vacía:
```
"C:\Program Files\PostgreSQL\18\bin\pg_restore.exe" -U postgres -d asistencia --clean --if-exists C:\Asistencia\Respaldos\asistencia_AAAAMMDD_HHMM.backup
```

## Paso 9: activar la descarga automática de los relojes

Hacerlo reloj por reloj, cuando el paso 4 funcione y se haya confirmado si Cronos borra los
registros del reloj al descargar (ver `docs\analisis_cronos.md`, alertas operativas).

En el panel: **Configuración → Relojes → (tocar el reloj)**:
1. Revisar IP, puerto y número de equipo, y cargar la **clave de comunicación** si ese reloj tiene
   una propia (si no, se usa la clave general cargada al instalar el conector).
2. Tildar **Descargar desde este sistema**, elegir la **frecuencia** (cada 15 min, 30 min, 1 h…)
   y, si se quiere, la **franja horaria**.
3. Guardar. El conector lo descarga en el próximo minuto que le toque; con **Descargar ahora** se
   fuerza una descarga. El resultado de la última descarga queda en la ficha del reloj.

Cada CSV descargado se importa solo y se comprime en `C:\Lector_HF19N\salida\importados`.

## Paso 10: instalar el panel web

En PowerShell como Administrador, desde la carpeta del paquete:
```
powershell -ExecutionPolicy Bypass -File .\instalacion\04_instalar_web.ps1
```
- Usa la misma conexión a la base que el conector, así que no vuelve a pedir esa clave.
- Pregunta si se quiere crear el **usuario Administrador** del panel: responder S y elegir usuario y clave.
- Deja el panel funcionando como servicio **Asistencia.Web**.

Desde cualquier PC de la red, abrir el navegador en **http://ASISTENCIA:5000**
(o con la IP del servidor). Con ese usuario se crean los demás desde la pestaña **Usuarios**.

**Ajuste inicial de horarios:** en **Configuración → Horarios**, en el horario **FLEXIBLE MEDIAS (FLX.MD)**,
tocar **marcar como optativo** en la línea del sábado. Así, quien no viene el sábado no figura como ausente.
Esta marca es propia del sistema nuevo: la sincronización con Cronos la conserva.

**Ajuste inicial de feriados:** en **Configuración → Feriados**, quitar los que la empresa no aplica. Por ejemplo, el
Día del Empleado de Comercio de 2026: en Cronos figuran el 23/09 y el 28/09, pero la empresa lo pasó al lunes 28.
Se quita el **23/09**. Un feriado de Cronos que se quita o se edita acá no vuelve a cargarse.

## Actualizar el sistema más adelante

Copiar el paquete nuevo, descomprimirlo y volver a ejecutar `02_instalar_conector.ps1` y `04_instalar_web.ps1`.
Detiene el servicio, reemplaza los programas conservando `appsettings.json`, aplica los cambios
de tablas y lo vuelve a iniciar. La clave de `asistencia_admin` la toma del respaldo diario (paso 8); si
no está registrado, la pide.

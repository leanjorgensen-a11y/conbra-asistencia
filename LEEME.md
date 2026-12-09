# Asistencia

Sistema propio de control horario. Convive con Cronos y lo reemplaza de a poco.

| Proyecto | Qué hace |
|---|---|
| `src/Asistencia.Datos` | Modelo (EF Core + Npgsql), migraciones e importador de CSV. |
| `src/Asistencia.Web` | Panel web (Razor Pages): asistencia del día, empleados, correcciones, novedades y usuarios. Cada usuario gestiona su foto, sus datos y su clave en **Mi cuenta** (su nombre, abajo en el menú). |
| `src/Asistencia.Conector` | Servicio de Windows: descarga del reloj, importación, padrón desde Cronos. |
| `tests/Asistencia.Pruebas` | Pruebas unitarias. |
| `db/` | Scripts SQL de instalación. |

## Base de datos `asistencia`

PostgreSQL pasa a minúsculas los nombres sin comillas, así que la base se llama `asistencia`.

| Tabla / vista | Contenido |
|---|---|
| `relojes` | Un registro por reloj (IP + número de equipo). Se crea solo en la primera importación. |
| `empleados` | `numero_reloj` = `usuario_id_raw` del reloj = `personas.per_numero` de Cronos. |
| `importaciones` | Cada CSV procesado: SHA-256, filas leídas, nuevas, ya cargadas, rechazadas. |
| `fichadas_originales` | Las fichadas como las entrega el reloj. **Solo inserción**: un trigger rechaza UPDATE, DELETE y TRUNCATE. |
| `fichadas_rechazadas` | Líneas del CSV que no se pudieron cargar, textuales y con el motivo. |
| `v_fichadas` | Fichadas + empleado (LEFT JOIN). `empleado_id` NULL = número de reloj sin empleado. |
| `fichadas_cronos` | Historial de fichadas de Cronos (8 relojes, desde 2022). Aparte de `fichadas_originales` porque Cronos permite corregir fichadas a mano. |
| `v_fichadas_unificadas` | Fichadas del reloj + las de Cronos que el reloj no tiene (mismo reloj, número y minuto). Base para el cálculo. |
| `fichadas_ajustes` | Correcciones manuales: ALTA (fichada agregada) o BAJA (fichada sin efecto), siempre con motivo y usuario. No se borran: se anulan. |
| `novedades_horarias` | Novedades por intervalo dentro del día (salida al médico, trámite), con justificación. |
| `v_fichadas_efectivas` | Lo que vale para el cálculo: fichadas unificadas menos las BAJAS más las ALTAS. |
| `conceptos` | Hs Normales, Hs Extras 50, Hs Extras 100, etc. (traídos de Cronos). |
| `horarios` / `jornadas` | Horarios y sus reglas por día. Horas en minutos desde medianoche; más de 1440 = día siguiente. |
| `empleado_horarios` | Horario habitual de cada empleado, con vigencia desde/hasta. |
| `feriados`, `justificaciones` | Catálogos traídos de Cronos. |
| `novedades` / `novedad_empleados` | Excepciones por rango de fechas: justificaciones (vacaciones, enfermedad…) y cambios de horario. |
| `plantillas_biometricas` | Caras, huellas y tarjetas de proximidad de cada empleado (int32 little-endian, como las usa el SDK del reloj). Se copian de Cronos (`Conector:Cronos:Plantillas`, solo las nuevas o cambiadas, nunca se borran) para poder volver a enrolar sin Cronos. Dato sensible: no se muestra en el panel. |
| `seguridad.auditoria` | Quién hizo qué y cuándo desde el panel: altas, modificaciones (antes y después) y bajas, ingresos, salidas y cambios de clave. Lo que hace el Conector no se registra. Se consulta y se purga por fechas en **Auditoría** (solo Administrador). |

Sin duplicados: cada fichada se identifica por reloj + usuario + fecha/hora + modo de verificación.
Una descarga nueva repite todo lo que el reloj conserva y solo se insertan las fichadas que faltan.
`tmachine_raw` no sirve como clave: vale -1 hasta agosto de 2026 y después se reinicia.

## Instalación en el servidor (Windows Server 2025)

Guía paso a paso: **`docs/instalacion_servidor.md`**.

Para generar el paquete de instalación (desde la PC de desarrollo): `./publicar.sh` crea
`dist/Asistencia_<fecha>.zip` con el conector listo para Windows, los scripts de `instalacion/`,
los SQL de `db/` y la documentación.

| Script | Para qué |
|---|---|
| `instalacion/01_preparar_windows.ps1` | Zona horaria, Windows Update sin reinicios automáticos, energía, carpetas y firewall. |
| `instalacion/02_instalar_conector.ps1` | Instala o actualiza el servicio. Crea o actualiza las tablas y guarda las claves en el servicio. |
| `instalacion/03_respaldo.ps1 -Registrar` | Respaldo diario de la base a las 23:00, con 30 días de retención. |
| `instalacion/04_instalar_web.ps1` | Instala o actualiza el panel web (puerto 5000) y crea el primer Administrador. |

## Cómo trabaja el servicio

Cada `IntervaloMinutos` (60 por defecto):

1. Si `Conector:Lector:Habilitado` es true, ejecuta `LectorHF19N.exe --descargar`. La clave del reloj
   viaja en la variable `HF19N_CLAVE`, así que **hay que recompilar el lector** con `03_Recompilar.cmd`
   (`src\Lector.cs` ya tiene el cambio). Configurar la clave como variable de entorno del servicio
   (`Conector__Lector__Clave`), no en el appsettings.
2. Importa todo `fichadas_equipo*_*.csv` de la carpeta (los `.partial` se ignoran). Si un archivo
   falla, queda en la carpeta y se reintenta en el próximo ciclo.
3. Comprime cada CSV importado en `salida\importados\*.csv.gz` y borra los que superen `RetencionDiasArchivo`.

Con `Conector:Cronos:Habilitado` trae de Cronos, cada `IntervaloHoras`: conceptos, justificaciones,
feriados, horarios con sus jornadas, empleados (padrón y horario habitual) y novedades. La conexión
se abre en modo solo lectura con el usuario `cronos_lectura` (`db/02_usuario_lectura_cronos.sql`).
Mientras convivan los dos sistemas, Cronos manda: lo que tiene `cronos_id` se sobrescribe en cada
sincronización. Si cambia el horario de una persona, se cierra la vigencia anterior y se abre una
nueva desde ese día. No se traen huellas ni plantillas faciales.

Con `Conector:Cronos:Fichadas` (true por defecto) cada sincronización trae también las fichadas
nuevas de Cronos (incremental, por `idfichada`).

Con `Conector:Cronos:Padron` en false (true por defecto) Cronos deja de traer padrón, horarios,
feriados y novedades, y no pisa más lo que se carga en Asis; se siguen trayendo solo las fichadas.
Es el primer paso del corte: se cambia en el `appsettings.json` del servidor (la actualización lo
conserva) y se reinicia el servicio Asistencia.Conector.

Comandos manuales:
- `Asistencia.Conector.exe --sincronizar-cronos`: relojes, padrón, horarios, feriados, novedades.
- `Asistencia.Conector.exe --fichadas-cronos`: lo anterior más las fichadas nuevas de Cronos.
  La primera vez trae todo el historial (unas 704 mil fichadas, menos de un minuto).
- `Asistencia.Conector.exe --fichadas-cronos --completo`: vuelve a leer todo el historial para
  reflejar correcciones manuales hechas en Cronos. Las que ya no existen en Cronos se marcan con
  `borrada_en_cronos`; no se borran.

El análisis de la base de Cronos está en `docs/analisis_cronos.md`.

## Desarrollo

```
dotnet build
dotnet test
dotnet ef migrations add <Nombre> -p src/Asistencia.Datos -s src/Asistencia.Datos -o Migraciones
```

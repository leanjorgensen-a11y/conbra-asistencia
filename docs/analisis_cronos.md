# Análisis de la base de Cronos (CRONOSXXI)

Relevado el 08/10/2026 con el usuario `cronos_lectura`, en modo solo lectura.
PostgreSQL 12.6 en 192.168.0.102. 49 tablas.

## Alertas operativas

1. **Siete de los ocho relojes no tienen fichadas desde el 26–28/09/2026.** Solo Administración
   (reloj 1) tiene fichadas de hoy. Hay que revisar si Cronos está descargando los demás.

   | Reloj | IP | Última fichada en Cronos |
   |---|---|---|
   | 1 ADMINISTRACION | 192.168.1.220 | 08/10/2026 |
   | 2 CORTE | 192.168.1.221 | 26/09/2026 |
   | 3 P.INDUSTRIAL | 192.168.10.11 | 28/09/2026 |
   | 4 MEDIAS | 192.168.1.222 | 27/09/2026 |
   | 5 MANTENIMIENTO | 192.168.9.104 | 26/09/2026 |
   | 6 TEJIDO | 192.168.1.223 | 26/09/2026 |
   | 7 DEPOSITO | 192.168.1.224 | 26/09/2026 |
   | 8 ESTAMPADO | 192.168.1.225 | 26/09/2026 |

2. **`cfgcomunicacion.com_borrar = True`** (en el manual de OpcomXXI: "Borrar registraciones" después de
   cada lectura automática). El reloj 1 conserva 53.860 fichadas desde enero, así que en ese modelo no se
   borran físicamente (probablemente solo se marcan como leídas). El lector nuevo lee todas las fichadas
   guardadas (ReadAllGLogData) y además se copia el historial de la base de Cronos: no hay pérdida.
   Texto original de la alerta:: la configuración general de Cronos indica borrar los
   registros del reloj después de leerlos. El reloj 1 conserva fichadas solo desde el 28/01/2026 a las 14:28,
   aunque Cronos tiene historial de ese reloj desde 2022. Si Cronos borra al descargar, el
   conector nuevo puede perder lo que Cronos lea y borre primero. Confirmar en la pantalla de
   comunicaciones de Cronos.

## Validación de fichadas (reloj 1)

Comparación día por día entre Cronos y el CSV del lector, desde el 28/01/2026: coinciden 201 de 218 días.

- 28/01: el reloj ya no conserva las fichadas anteriores a las 14:28.
- 08/10: Cronos tiene fichadas posteriores a la descarga del CSV.
- 15 días con una fichada más en el CSV: Cronos descarta fichadas repetidas dentro de 5 minutos
  (`com_minutos_duplicado = 5`). Nuestra base conserva todas; el filtrado irá en el cálculo.

`fichadas.fichada_evento` de Cronos es el mismo valor que `modo_verificacion_raw` del lector
(409, 3, 436, 30…). Es el método de identificación, no el sentido entrada/salida.

## Tablas relevantes

| Tabla | Filas | Uso |
|---|---|---|
| `personas` | 587 (577 sin baja) | Padrón. `per_horario` = horario habitual. Contiene plantillas faciales (`per_tmpface`): no se importan. |
| `horarios` | 18 | Encabezado del horario. `hor_tipo`: 2 corrido, 3 flexible, 5 rotativo. |
| `jornadas_corridas` / `_flexibles` / `_partidas` | 80 / 20 / 0 | Reglas por día. Hay jornadas huérfanas de horarios borrados. |
| `conceptos` | 25 | Normales, extras 50/100/150, nocturnas, feriado, tardanzas, ausencias… |
| `feriados` | 66 | Fechas `yyyyMMdd` en `fer_fechastr`. |
| `justificaciones` | 41 | Vacaciones, enfermedad, ART, etc. |
| `novedades` + `rel_novedad_persona` | 9.476 / 15.599 | Excepciones por rango: J justificación, H cambio de horario, A anormalidad, F feriado. |
| `resultados` | 736.057 | Una fila por persona y día con el horario aplicado. **No guarda horas calculadas**: Cronos las calcula al emitir el informe. |
| `fichadas` | 704.412 | Historial de los 8 relojes desde 04/2022. `fichada_hora` en minutos. |
| `transacciones` | 704.412 | Copia de las fichadas con otro formato. |
| `cfgasistencia` | 1 | Extras mínimo 30 min; sábado inglés con concepto Extras 100 desde las 13:00. Nocturnas no discriminadas. |
| `auditoria` | 25.467 | Log de cambios hechos en Cronos. |

## Horarios en uso (empleados sin baja)

| Horario | Empleados | Tipo | Regla |
|---|---|---|---|
| FLX.MD (Flexible Medias) | 507 | Flexible | L–V: 8 h normales y hasta 12 h más al 50 %. Sáb: 4 h normales, 4 h al 50 % y otras 4 h al 50 %. Dom: hasta 12 h al 100 %. |
| Admin | 24 | Corrido | L–V 07:00–15:00. Antes de la entrada y después de la salida: extras 50 %. |
| 6:00-14:00 | 16 | Corrido | L–V 06:00–14:00, sáb 06:00–10:00. Extras 50 % fuera de horario. |
| Dis | 10 | Corrido | L–V 08:00–16:00, sáb 08:00–12:00. |
| FLEXMT | 10 | Flexible | Como FLX.MD; el sábado son 4 h normales y hasta 12 h al 50 %. |
| Otros 8 horarios | 1–3 c/u | | |

Ningún empleado activo tiene horario rotativo. La rotación de turnos noche se hace con
novedades semanales “CAMBIO HR” al horario `FlexNoc`.

Si se cuentan solo las personas con fichadas desde agosto de 2026, hay unas 418 activas:
371 con FLX.MD, 21 con Admin, 8 con Dis, 8 con 6:00-14:00 y 5 con FLEXMT.

## Interpretación de campos (a confirmar)

- Horas en minutos desde medianoche; más de 1440 = día siguiente. `-9999` = sin valor; `-1` = sin concepto.
- `jor_diasstr`: siete caracteres, de lunes a domingo (`1111100` = L–V).
- `jor_exe` / `jor_exs`: desde y hasta qué hora se permiten horas extras (confirmado en el manual de Asis XXI).
- `jor_ext1` / `ext2` / `ext3`: concepto de las extras anteriores / intermedias (en la pausa o el corte) / posteriores.
- Flexibles: `concepto1` + `cantidad1` minutos, después `concepto2` + `cantidad2`, después `concepto3`.
  `jor_cambio_dia`: hora en que empieza el día para ordenar fichadas; `jor_entrada_tope`: llegada tarde después de esa hora.
- `conceptos.con_ul` (30) y `con_tolerancia` (5): redondeo en bloques de 30 min; si al bloque le faltan menos de 5 min, redondea hacia arriba.
- `hor_calculo`: P = parcial (redondea cada tramo de extras y suma), T = total (suma y redondea).
- `hor_pausa_descontar`: N no descuenta, T teórica (siempre el tiempo de pausa), R real (la pausa tomada).
- Rotativos: las jornadas duran `jor_diasnum` días seguidos y el ciclo se repite; arranca en
  `personas.per_inicio_rotacion` (vacío en todas las personas hoy). Un flexible también puede rotar (Rot.MN).
- Fuente: https://www.cronos.com.ar/descargas/ManualAsisXXI.pdf (módulo de asistencia).

## Modificaciones manuales y borrados (auditoría)

- 127 correcciones manuales de fichadas ("MMD Fichadas") entre 2022 y 11/2025, por ejemplo 08:06 → 08:00
  o una salida agregada.
- **Las correcciones no se conservan.** Caso verificado: el 07/11/2025 a las 14:56 se corrigió
  una entrada de 08:06 a 08:00 (legajo 02013). Ese día se reprocesó a las 14:58, y el 10/11/2025 se
  reprocesó de septiembre a diciembre. Hoy `fichadas` y `fichadasresultado` siguen mostrando 08:06.
  Todo indica que cada reproceso vuelve a armar el día con las fichadas del reloj.
  Falta confirmarlo en la pantalla de reproceso de Cronos.
- Consecuencia: el historial de Cronos equivale a lo que registró el reloj. Las correcciones se
  hacen en el sistema nuevo (`fichadas_ajustes`), sin modificar nunca la fichada original.
- Las salidas parciales (médico, trámite) se cargan en Cronos como novedad de día completo con
  justificación (CONS, TRAM…). Cronos no tiene novedades por intervalo; el sistema nuevo sí
  (`novedades_horarias`).
- 6 borrados completos de fichadas en relojes ("Borra todas fic"); los últimos, el 07/01/2026.

## Importación del historial (prueba del 08/10/2026)

- 704.412 fichadas importadas en 16 segundos, sin omitir ninguna. Repetir la importación no cambia nada.
- Reloj 1: las 53.842 fichadas de Cronos dentro del período del CSV tienen su par en el reloj
  (mismo número y minuto). La vista unificada no duplica.
- 143 números de reloj (unas 32 mil fichadas, 24 de 2026) son de personas borradas del padrón
  de Cronos: se conservan, pero sin empleado asociado.

## Armado de días (septiembre de 2026, 416 empleados, 8.121 días)

- 2 fichadas: 91 %; 4 fichadas (con salida al mediodía): 4 %; cantidad impar (incompletos): 5,4 %.
- Promedio trabajado en días completos: 9,1 h.
- ~~506 días de más de 14 h~~: **eran turnos noche (22 a 06) y tarde (14 a 01) mal armados** al
  cortar el día a la medianoche. Con el armado por secuencia (sin cortar a la medianoche):
  jornadas incompletas 0,7 % (antes 5,4 %), turnos de más de 14 h: 2 (antes 506); 515 turnos noche
  y 317 turnos tarde que terminan al día siguiente.
- Hay turnos de 12 h reales (05 a 18, 17 a 06, 14 a 03): el aviso de "turno largo" está en 13 h.
- Los turnos rotativos (mañana, tarde, noche) no siempre tienen el cambio de horario cargado en
  Cronos: por eso el sábado de una semana de turno noche puede figurar como "No vino".

## Licencia de Cronos

Según el manual de OpcomXXI (revisión 5, 2025), la licencia es digital y se renueva desde el propio
programa, que avisa 10 días antes del vencimiento. No hay rastros de licencia en la base ni en la librería
del reloj (SBXPCDLL.dll): el sistema nuevo no depende de ella.

-- Describe las tablas de horarios de Cronos para diseniar su importacion.
-- SOLO LECTURA: no modifica nada. Ejecutar con el usuario cronos_lectura (o postgres):
--   psql -h SERVIDOR_CRONOS -U cronos_lectura -d CRONOSXXI -f 04_estructura_horarios_cronos.sql -o estructura_cronos.txt
-- Compartir el archivo estructura_cronos.txt. No incluye nombres ni datos personales:
-- de personas solo se listan las columnas, sin filas.

SET default_transaction_read_only = on;
\pset pager off
\pset footer off

\echo '=== 1. Columnas de las tablas de horarios y de las que se relacionan con ellas ==='
SELECT c.table_name, c.ordinal_position AS pos, c.column_name, c.data_type,
       c.character_maximum_length AS largo, c.is_nullable AS nulo, c.column_default AS defecto
FROM information_schema.columns c
WHERE c.table_schema = 'public'
  AND (c.table_name IN ('horarios', 'jornadas_corridas', 'jornadas_flexibles', 'jornadas_partidas',
                        'feriados', 'novedades', 'justificaciones', 'personas',
                        'rel_persona_registradores', 'fichadasresultado')
       OR c.table_name ILIKE '%horario%' OR c.table_name ILIKE '%jornada%'
       OR c.table_name ILIKE '%turno%' OR c.table_name ILIKE '%feriado%'
       OR c.table_name ILIKE '%rotac%' OR c.table_name ILIKE '%franco%')
ORDER BY c.table_name, c.ordinal_position;

\echo '=== 2. Columnas de cualquier tabla que mencionen horario, jornada o turno (asignacion a personas) ==='
SELECT table_name, column_name, data_type
FROM information_schema.columns
WHERE table_schema = 'public'
  AND (column_name ILIKE '%horario%' OR column_name ILIKE '%jornada%' OR column_name ILIKE '%turno%')
ORDER BY table_name, column_name;

\echo '=== 3. Claves foraneas entre tablas ==='
SELECT tc.table_name AS tabla, kcu.column_name AS columna,
       ccu.table_name AS referencia, ccu.column_name AS columna_ref
FROM information_schema.table_constraints tc
JOIN information_schema.key_column_usage kcu
  ON tc.constraint_name = kcu.constraint_name AND tc.table_schema = kcu.table_schema
JOIN information_schema.constraint_column_usage ccu
  ON tc.constraint_name = ccu.constraint_name AND tc.table_schema = ccu.table_schema
WHERE tc.constraint_type = 'FOREIGN KEY' AND tc.table_schema = 'public'
ORDER BY 1, 2;

\echo '=== 4. Cantidad de filas ==='
SELECT 'horarios' AS tabla, count(*) FROM horarios
UNION ALL SELECT 'jornadas_corridas', count(*) FROM jornadas_corridas
UNION ALL SELECT 'jornadas_flexibles', count(*) FROM jornadas_flexibles
UNION ALL SELECT 'jornadas_partidas', count(*) FROM jornadas_partidas
UNION ALL SELECT 'feriados', count(*) FROM feriados
UNION ALL SELECT 'novedades', count(*) FROM novedades
UNION ALL SELECT 'justificaciones', count(*) FROM justificaciones
UNION ALL SELECT 'fichadasresultado', count(*) FROM fichadasresultado;

\echo '=== 5. Contenido de horarios y jornadas (no tienen datos personales) ==='
SELECT * FROM horarios LIMIT 50;
SELECT * FROM jornadas_corridas LIMIT 50;
SELECT * FROM jornadas_flexibles LIMIT 50;
SELECT * FROM jornadas_partidas LIMIT 50;

\echo '=== 6. Feriados (ultimos 40) ==='
SELECT * FROM feriados ORDER BY 1 DESC LIMIT 40;

-- novedades y justificaciones pueden tener datos por persona: solo se listan sus columnas (seccion 1).

-- Ejecutar en el servidor de Cronos (PostgreSQL 12.6) como superusuario (postgres).
-- En pgAdmin: abrir el Query Tool sobre la base CRONOSXXI y ejecutar todo (F5).
-- Crea un usuario que SOLO puede leer las tablas que necesita el conector.
-- Reemplazar CAMBIAR por una clave antes de ejecutar.

CREATE ROLE cronos_lectura LOGIN PASSWORD 'CAMBIAR' NOSUPERUSER NOCREATEDB NOCREATEROLE;
ALTER ROLE cronos_lectura SET default_transaction_read_only = on;

-- Si la base aparece en pgAdmin con otro nombre (por ejemplo en minusculas), corregirlo aca.
GRANT CONNECT ON DATABASE "CRONOSXXI" TO cronos_lectura;

GRANT USAGE ON SCHEMA public TO cronos_lectura;
-- Lectura de todas las tablas de Cronos (sigue siendo solo lectura: no hay INSERT/UPDATE/DELETE).
GRANT SELECT ON ALL TABLES IN SCHEMA public TO cronos_lectura;

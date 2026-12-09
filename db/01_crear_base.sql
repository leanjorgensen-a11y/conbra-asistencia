-- Ejecutar UNA vez en el servidor nuevo (PostgreSQL 18), conectado como postgres:
--   psql -U postgres -f 01_crear_base.sql
-- Reemplazar las claves antes de ejecutar.
--
-- asistencia_admin : duenio del esquema. Lo usa "Asistencia.Conector --migrar".
-- asistencia_app   : el servicio y el panel web. Puede leer e insertar, no cambiar la estructura.

CREATE ROLE asistencia_admin LOGIN PASSWORD 'CAMBIAR_ADMIN';
CREATE ROLE asistencia_app   LOGIN PASSWORD 'CAMBIAR_APP';

CREATE DATABASE asistencia
    OWNER asistencia_admin
    ENCODING 'UTF8'
    TEMPLATE template0;

\connect asistencia

REVOKE ALL ON SCHEMA public FROM PUBLIC;
ALTER SCHEMA public OWNER TO asistencia_admin;
GRANT USAGE ON SCHEMA public TO asistencia_app;

-- Permisos para todo lo que cree asistencia_admin de ahora en adelante (migraciones),
-- en cualquier esquema (public y seguridad).
ALTER DEFAULT PRIVILEGES FOR ROLE asistencia_admin
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO asistencia_app;
ALTER DEFAULT PRIVILEGES FOR ROLE asistencia_admin
    GRANT USAGE, SELECT ON SEQUENCES TO asistencia_app;

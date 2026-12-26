\getenv migration MIGRATION_PASSWORD
\getenv runtime RUNTIME_PASSWORD
CREATE ROLE sg_migrate LOGIN PASSWORD :'migration';
CREATE ROLE sg_runtime LOGIN PASSWORD :'runtime' NOBYPASSRLS;
REVOKE ALL ON DATABASE servicegrid FROM PUBLIC;
GRANT CONNECT ON DATABASE servicegrid TO sg_migrate, sg_runtime;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE, CREATE ON SCHEMA public TO sg_migrate;
GRANT USAGE ON SCHEMA public TO sg_runtime;

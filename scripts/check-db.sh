#!/bin/sh
set -eu
docker compose exec -T db sh -ec '
export PGHOST=127.0.0.1 PGDATABASE=servicegrid
PGPASSWORD="$MIGRATION_PASSWORD" psql -v ON_ERROR_STOP=1 -U sg_migrate -c "BEGIN; CREATE TABLE probe(id int); ROLLBACK"
export PGPASSWORD="$RUNTIME_PASSWORD" PGUSER=sg_runtime
psql -v ON_ERROR_STOP=1 -c "SELECT current_user"
if psql -v ON_ERROR_STOP=1 -c "BEGIN; CREATE TABLE probe(id int); ROLLBACK"; then exit 1; fi
'

#!/bin/sh
set -eu
for migration in db/[0-9]*.sql; do
    docker compose exec -T db sh -ec 'PGPASSWORD="$MIGRATION_PASSWORD" psql -X -1 -v ON_ERROR_STOP=1 -h 127.0.0.1 -U sg_migrate servicegrid' <"$migration"
done

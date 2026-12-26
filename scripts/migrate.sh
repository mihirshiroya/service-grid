#!/bin/sh
set -eu
# Bootstrap the trusted extension for existing local volumes as well as new databases.
docker compose exec -T db psql -X -v ON_ERROR_STOP=1 -U postgres -d servicegrid -c "CREATE EXTENSION IF NOT EXISTS btree_gist"
for migration in db/[0-9]*.sql; do
    docker compose exec -T db sh -ec 'PGPASSWORD="$MIGRATION_PASSWORD" psql -X -1 -v ON_ERROR_STOP=1 -h 127.0.0.1 -U sg_migrate servicegrid' <"$migration"
done

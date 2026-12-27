#!/bin/sh
set -eu
# Separate ephemeral database. No shared volumes or existing company data.
. scripts/local-env.sh
name="sg-isolation-$$"
docker run -d --rm --name "$name" -p 127.0.0.1::5432 \
    --env-file .env -e POSTGRES_DB=servicegrid \
    -v "$PWD/db/init.sql:/docker-entrypoint-initdb.d/init.sql:ro" \
    "$(docker compose config --images | head -1)" \
    -c autovacuum_naptime=1s -c archive_mode=on -c archive_timeout=300 \
    -c 'archive_command=mkdir -p /tmp/sg-wal && cp %p /tmp/sg-wal/%f.tmp && mv /tmp/sg-wal/%f.tmp /tmp/sg-wal/%f' >/dev/null
trap 'docker stop "$name" >/dev/null' EXIT
for attempt in $(seq 1 30); do
    if docker exec "$name" pg_isready -h 127.0.0.1 -U postgres -d servicegrid >/dev/null; then break; fi
    sleep 1
done
(
    for file in db/[0-9]*.sql tests/Isolation/fixtures.sql; do
        echo 'BEGIN;'
        cat "$file"
        printf '\nCOMMIT;\n'
    done
) | docker exec -i "$name" sh -ec 'PGPASSWORD="$MIGRATION_PASSWORD" psql -Xq -v ON_ERROR_STOP=1 -h 127.0.0.1 -U sg_migrate servicegrid'
DB_PORT=$(docker port "$name" 5432/tcp | cut -d: -f2)
export DB_PORT
. scripts/local-env.sh
configuration=${CONFIGURATION:-Debug}
dotnet test tests/Isolation --no-build -c "$configuration"
docker exec -i "$name" psql -Xq -v ON_ERROR_STOP=1 -U postgres servicegrid <tests/Isolation/alerts.sql
python tests/worker.py "$name" "$configuration"
sh scripts/restore-test.sh "$name"
sh scripts/pitr-check.sh "$name"

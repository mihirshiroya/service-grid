#!/bin/sh
set -eu
# Bootstrap the trusted extension for existing local volumes as well as new databases.
docker compose exec -T db psql -X -v ON_ERROR_STOP=1 -U postgres -d servicegrid -c "CREATE EXTENSION IF NOT EXISTS btree_gist"
# A later migration may expand a constraint beyond what an earlier one permits.
# Apply each file once and record it in the same transaction as its DDL.
for migration in db/[0-9]*.sql; do
    {
        cat <<'SQL'
SELECT pg_advisory_xact_lock(483762);
CREATE TABLE IF NOT EXISTS schema_history(filename text PRIMARY KEY, installed_at timestamptz DEFAULT now());
SELECT NOT EXISTS (SELECT FROM schema_history WHERE filename=:'file') AS pending \gset
\if :pending
SQL
        cat "$migration"
        cat <<'SQL'

INSERT INTO schema_history(filename) VALUES (:'file');
\endif
SQL
    } | docker compose exec -T db sh -ec 'PGPASSWORD="$MIGRATION_PASSWORD" psql -X -1 -v ON_ERROR_STOP=1 -v file="$1" -h 127.0.0.1 -U sg_migrate servicegrid' sh "$migration"
done

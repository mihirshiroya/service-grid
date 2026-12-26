#!/bin/sh
set -eu
docker compose exec -T db sh -ec 'PGPASSWORD="$MIGRATION_PASSWORD" psql -X -1 -v ON_ERROR_STOP=1 -h 127.0.0.1 -U sg_migrate servicegrid' <db/001_outbox.sql

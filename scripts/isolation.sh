#!/bin/sh
set -eu
. scripts/test-database.sh
configuration=${CONFIGURATION:-Debug}
dotnet test tests/Isolation --no-build -c "$configuration"
docker exec -i "$name" psql -Xq -v ON_ERROR_STOP=1 -U postgres servicegrid <tests/Isolation/alerts.sql
docker exec -i "$name" psql -Xq -v ON_ERROR_STOP=1 -U postgres servicegrid <tests/Isolation/mail-outage.sql
python tests/worker.py "$name" "$configuration"
sh scripts/restore-test.sh "$name"
sh scripts/pitr-check.sh "$name"

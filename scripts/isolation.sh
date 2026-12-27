#!/bin/sh
set -eu
. scripts/test-database.sh
configuration=${CONFIGURATION:-Debug}
if [ "${GITHUB_ACTIONS:-}" = true ]; then
    export SG_LIST_TIMING="$RUNNER_TEMP/servicegrid-p95-$$"
fi
if ! dotnet test tests/Isolation --no-build -c "$configuration"; then
    if [ "${GITHUB_ACTIONS:-}" = true ] && [ -s "$SG_LIST_TIMING" ]; then
        echo "::error::Integration suite failed. Load test p95 in ms, list $(cat "$SG_LIST_TIMING")"
    fi
    exit 1
fi
docker exec -i "$name" psql -Xq -v ON_ERROR_STOP=1 -U postgres servicegrid <tests/Isolation/alerts.sql
docker exec -i "$name" psql -Xq -v ON_ERROR_STOP=1 -U postgres servicegrid <tests/Isolation/mail-outage.sql
python tests/worker.py "$name" "$configuration"
sh scripts/restore-test.sh "$name"
sh scripts/pitr-check.sh "$name"

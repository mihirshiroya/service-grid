#!/bin/sh
set -eu
export NG_CLI_ANALYTICS=false
export CONFIGURATION=${CONFIGURATION:-Release}
stage="progress and reconciliation"
report_failure() {
    status=$?
    if [ "$status" -ne 0 ] && [ "${GITHUB_ACTIONS:-}" = true ]; then
        echo "::error::ServiceGrid verification failed during $stage"
    fi
    exit "$status"
}
trap report_failure EXIT
python scripts/progress.py --check
python tests/reconcile.py
stage="backend build and formatting"
dotnet restore --locked-mode
dotnet build -c "$CONFIGURATION" --no-restore -m:3
dotnet format whitespace --verify-no-changes --no-restore
stage="backend unit tests"
dotnet test tests/Unit -c "$CONFIGURATION" --no-build
stage="Angular install, formatting, build and tests"
(
    cd web
    npm ci --no-audit
    npx prettier --check 'src/**/*.{ts,css,html}'
    npm run build
    npm test -- --watch=false
)
stage="database initialization and upgrade"
if [ ! -f .env ]; then sh scripts/init-env.sh; fi
# Rootless PostgreSQL must read this public, credential-free bind mount.
chmod 644 db/init.sql
docker compose up -d --wait
sh scripts/check-db.sh
sh scripts/migrate.sh
stage="PostgreSQL isolation, worker and recovery"
sh scripts/isolation.sh
stage="browser, OpenAPI and worker smoke"
sh scripts/smoke.sh

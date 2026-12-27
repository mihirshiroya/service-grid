#!/bin/sh
set -eu
export NG_CLI_ANALYTICS=false
python scripts/progress.py --check
python tests/reconcile.py
dotnet restore --locked-mode
dotnet build --no-restore -m:3
dotnet format whitespace --verify-no-changes --no-restore
dotnet test tests/Unit --no-build
(
    cd web
    npm ci --no-audit
    npx prettier --check 'src/**/*.{ts,css,html}'
    npm run build
    npm test -- --watch=false
)
if [ ! -f .env ]; then sh scripts/init-env.sh; fi
# Rootless PostgreSQL must read this public, credential-free bind mount.
chmod 644 db/init.sql
docker compose up -d --wait
sh scripts/check-db.sh
sh scripts/migrate.sh
sh scripts/isolation.sh
sh scripts/smoke.sh

#!/bin/sh
# Local or CI only. Requires the toolchain in docs/COMMANDS.md.
set -eu
export CONFIGURATION=Release NG_CLI_ANALYTICS=false
test -f .env || sh scripts/init-env.sh
dotnet restore --locked-mode
dotnet build --no-restore -c Release -m:3
dotnet test tests/Unit --no-build -c Release
(cd web && npm ci --no-audit && npm run build -- --configuration production && npm test -- --watch=false)
docker compose up -d --wait
sh scripts/check-db.sh
sh scripts/migrate.sh
sh scripts/isolation.sh
sh scripts/smoke.sh

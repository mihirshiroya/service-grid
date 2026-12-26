# Source from the repository root for local development only.
set -a
. ./.env
set +a
export DOTNET_ENVIRONMENT=Development
export ConnectionStrings__ServiceGrid="Host=127.0.0.1;Port=${DB_PORT:-55432};Maximum Pool Size=16;Database=servicegrid;Username=sg_runtime;Password=$RUNTIME_PASSWORD"
unset POSTGRES_PASSWORD MIGRATION_PASSWORD RUNTIME_PASSWORD

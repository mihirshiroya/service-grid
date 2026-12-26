#!/bin/sh
set -euC
umask 077
for name in POSTGRES_PASSWORD MIGRATION_PASSWORD RUNTIME_PASSWORD; do
    value=$(openssl rand -hex 24)
    echo "$name=$value"
done >.env

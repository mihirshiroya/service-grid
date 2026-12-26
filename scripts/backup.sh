#!/bin/sh
# Development Docker volume only. Choose a protected destination outside the checkout.
set -eu
umask 077
target=${1:?Pass a new absolute directory outside the checkout}
case "$target" in /*) ;; *) exit 2;; esac
case "$(realpath -m "$target")/" in "$PWD"/*) exit 2;; esac
mkdir -m 700 "$target"
docker compose exec -T db pg_dump -U postgres -Fc servicegrid >"$target/servicegrid.dump"
docker compose exec -T db pg_restore -l <"$target/servicegrid.dump" >/dev/null
if [ -n "${Evidence__Root:-}" ]; then
    tar -C "$Evidence__Root" -cf "$target/photos.tar" .
elif [ "$(docker compose exec -T db psql -XAtq -U postgres servicegrid -c 'SELECT count(*) FROM evidence')" != 0 ]; then
    echo 'Linked photos require Evidence__Root' >&2
    exit 1
fi
(cd "$target" && sha256sum ./* >SHA256SUMS)

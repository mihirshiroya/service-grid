#!/bin/sh
set -eu
. scripts/local-env.sh
query() {
    docker compose exec -T db sh -ec 'PGPASSWORD="$RUNTIME_PASSWORD" psql -XAtq -v ON_ERROR_STOP=1 -h 127.0.0.1 -U sg_runtime servicegrid'
}
id=$(cat /proc/sys/kernel/random/uuid)
enqueue() {
    echo "INSERT INTO system_outbox(id,kind) VALUES ('$id','probe') ON CONFLICT DO NOTHING;" | query
}
worker=src/Worker/bin/${CONFIGURATION:-Debug}/net10.0/Worker.dll
dotnet "$worker" &
first=$!
dotnet "$worker" &
second=$!
trap 'kill "$first" "$second" 2>/dev/null || true' EXIT
enqueue
for attempt in $(seq 1 30); do
    stamp=$(echo "SELECT processed_at FROM system_outbox WHERE id='$id';" | query)
    if [ -n "$stamp" ]; then break; fi
    sleep 1
done
test -n "$stamp"
enqueue
sleep 2
kill -0 "$first" "$second"
test "$(echo "SELECT count(*) FROM probe_receipts WHERE event_id='$id';" | query)" = 1
test "$(echo "SELECT processed_at FROM system_outbox WHERE id='$id';" | query)" = "$stamp"
echo "One receipt after replay"

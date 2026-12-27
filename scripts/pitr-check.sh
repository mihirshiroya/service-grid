#!/bin/sh
# Private recovery cluster inside the ephemeral isolation container only.
set -eu
case "$1" in sg-isolation-[0-9]*) ;; *) exit 2;; esac
docker exec -i --user postgres "$1" sh -eu <<'SCRIPT'
umask 077
base=$(mktemp -d /tmp/rehearsal.XXXXXX)
data="$base/data"
sql() { psql -XAtq -v ON_ERROR_STOP=1 servicegrid "$@"; }
test "$(sql -c 'show archive_mode')" = on
pg_basebackup -D "$data" -X stream --checkpoint=fast
sql <<'SQL'
CREATE TABLE recovery_marker(id int PRIMARY KEY);
INSERT INTO recovery_marker VALUES (1);
SELECT pg_create_restore_point('servicegrid_verified');
INSERT INTO recovery_marker VALUES (2);
SQL
segment=$(sql -c 'SELECT pg_walfile_name(pg_current_wal_insert_lsn())')
sql -c 'SELECT pg_switch_wal()'
start=$(date +%s)
for attempt in $(seq 1 60); do
    test -s "/tmp/sg-wal/$segment" && break
    sleep 1
done
test -s "/tmp/sg-wal/$segment"
archived=$(date +%s)
cat >>"$data/postgresql.auto.conf" <<CONF
listen_addresses = ''
unix_socket_directories = '$base'
archive_mode = off
restore_command = 'cp /tmp/sg-wal/%f %p'
recovery_target_name = 'servicegrid_verified'
recovery_target_action = 'promote'
CONF
touch "$data/recovery.signal"
pg_ctl -D "$data" -l "$base/recovery.log" -w start || { cat "$base/recovery.log"; exit 1; }
trap 'pg_ctl -D "$data" -m fast -w stop' EXIT
export PGHOST="$base"
test "$(sql -c 'SELECT string_agg(id::text,chr(44) ORDER BY id) FROM recovery_marker')" = 1
test "$(sql -U sg_runtime -c 'SELECT count(*) FROM ticket_samples')" = 0
sql -U sg_runtime <<'SQL' | grep -qx 'SG-1042'
BEGIN;
SELECT set_config('app.tenant_id',md5('A')::uuid::text,true),
       set_config('app.issuer','https://example.invalid',true),
       set_config('app.subject','shared',true);
SELECT number FROM ticket_samples;
ROLLBACK;
SQL
echo "PITR verified. Archive wait $((archived-start)) seconds. Recovery and access checks $(($(date +%s)-archived)) seconds."
SCRIPT

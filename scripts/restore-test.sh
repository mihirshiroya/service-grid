#!/bin/sh
# Rehearse only with generated data in the disposable integration-test instance.
set -eu
case "$1" in sg-isolation-[0-9]*) ;; *) exit 2;; esac
docker exec -i "$1" sh -eu <<'SCRIPT'
umask 077
started=$(date +%s)
pg_dump -U postgres -Fc servicegrid -f /tmp/pilot.dump
createdb -U postgres -T template0 pilot_recovery
pg_restore -U postgres -e -1 -d pilot_recovery /tmp/pilot.dump
check() {
    psql -XAtq -U sg_runtime -d "$1" -v ON_ERROR_STOP=1 <<'SQL'
SELECT count(*) FROM pg_class WHERE relnamespace='public'::regnamespace AND relrowsecurity AND relforcerowsecurity;
BEGIN;
SELECT set_config('app.tenant_id',md5('A')::uuid::text,true),
       set_config('app.issuer','https://example.invalid',true),
       set_config('app.subject','shared',true);
SELECT number FROM ticket_samples;
SELECT count(*) FROM attendance;
SELECT count(*) FROM workforce_profiles;
SELECT set_config('app.tenant_id',md5('B')::uuid::text,true);
SELECT * FROM fixture_status();
ROLLBACK;
SQL
}
check servicegrid >/tmp/before
check pilot_recovery >/tmp/after
diff -u /tmp/before /tmp/after
grep -qx 'SG-1042' /tmp/after
grep -qx '2|t' /tmp/after
test "$(psql -XAtq -U sg_runtime -d pilot_recovery -c 'SELECT count(*) FROM ticket_samples')" = 0
echo "PostgreSQL recovery verified including scoped reads and unscoped access denial"
echo "Backup, restore and checks took $(($(date +%s)-started)) seconds"
SCRIPT

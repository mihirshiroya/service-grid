#!/bin/sh
# Operator-only aggregate counts. No contact or message content.
set -eu
curl --max-time 5 -fsS "${API_ORIGIN:-http://127.0.0.1:5082}/health/live"
echo
docker compose exec -T db psql -X -U postgres servicegrid -v ON_ERROR_STOP=1 <<'SQL'
SELECT count(*) FILTER (WHERE dead_at IS NOT NULL) AS dead_events,
       count(*) FILTER (WHERE processed_at IS NULL AND dead_at IS NULL AND available_at < now()-interval '5 minutes') AS overdue_events
FROM company_outbox;
SELECT status,count(*) FROM deliveries GROUP BY status ORDER BY status;
SQL

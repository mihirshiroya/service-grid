-- Rehearse both thresholds against the synthetic plan, then discard the clock changes.
BEGIN;
DO $$
DECLARE company uuid; job uuid;
BEGIN
 SELECT tenant_id,id INTO STRICT company,job FROM occurrences LIMIT 1;
 PERFORM set_config('app.tenant_id',company::text,true);
 UPDATE company_events SET occurred_at=now()-interval '11 minutes' WHERE tenant_id=company;
 IF NOT EXISTS(SELECT FROM operational_alarms() WHERE issue='pending-event') THEN RAISE EXCEPTION 'stale alarm missing'; END IF;
 UPDATE tickets SET warn_at=now(),response_due=now()+interval '1 hour',resolution_warn=now(),resolution_due=now()+interval '2 hours' WHERE tenant_id=company AND id=job;
 PERFORM check_deadlines(); PERFORM check_deadlines();
 IF (SELECT count(*) FROM sla_alerts WHERE ticket_id=job AND stage='Warning')<>2 THEN RAISE EXCEPTION 'warning count'; END IF;
 UPDATE tickets SET response_due=now(),resolution_due=now() WHERE tenant_id=company AND id=job;
 PERFORM check_deadlines(); PERFORM check_deadlines();
 IF (SELECT count(*) FROM sla_alerts WHERE ticket_id=job AND stage='Breach')<>2 THEN RAISE EXCEPTION 'breach count'; END IF;
 SELECT tenant_id,id INTO STRICT company,job FROM stock LIMIT 1;
 PERFORM set_config('app.tenant_id',company::text,true);
 UPDATE stock SET on_hand=on_hand+1 WHERE id=job;
 IF reconcile_stock()<>1 THEN RAISE EXCEPTION 'stock mismatch not detected'; END IF;
 IF NOT EXISTS(SELECT FROM operational_alarms() WHERE issue='inventory') THEN RAISE EXCEPTION 'frozen stock alarm missing'; END IF;
 SELECT tenant_id INTO STRICT company FROM gateway_events LIMIT 1;
 PERFORM set_config('app.tenant_id',company::text,true);
 UPDATE gateway_events SET recorded=now()-interval '2 days' WHERE tenant_id=company;
 IF NOT EXISTS(SELECT FROM operational_alarms() WHERE issue='settlement-mismatch') THEN RAISE EXCEPTION 'settlement alarm missing'; END IF;
END $$;
ROLLBACK;

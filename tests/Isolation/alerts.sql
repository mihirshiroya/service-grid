-- Rehearse both thresholds against the synthetic plan, then discard the clock changes.
BEGIN;
DO $$
DECLARE company uuid; job uuid;
BEGIN
 SELECT tenant_id,id INTO STRICT company,job FROM occurrences LIMIT 1;
 PERFORM set_config('app.tenant_id',company::text,true);
 UPDATE tickets SET warn_at=now(),response_due=now()+interval '1 hour',resolution_warn=now(),resolution_due=now()+interval '2 hours' WHERE tenant_id=company AND id=job;
 PERFORM check_deadlines(); PERFORM check_deadlines();
 IF (SELECT count(*) FROM sla_alerts WHERE ticket_id=job AND stage='Warning')<>2 THEN RAISE EXCEPTION 'warning count'; END IF;
 UPDATE tickets SET response_due=now(),resolution_due=now() WHERE tenant_id=company AND id=job;
 PERFORM check_deadlines(); PERFORM check_deadlines();
 IF (SELECT count(*) FROM sla_alerts WHERE ticket_id=job AND stage='Breach')<>2 THEN RAISE EXCEPTION 'breach count'; END IF;
END $$;
ROLLBACK;

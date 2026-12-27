-- Replay a synthetic booking after an outage. Discard every fixture change.
BEGIN;
DO $$
DECLARE company uuid; booking uuid; message uuid; op uuid;
BEGIN
 SELECT tenant_id,visit_id INTO STRICT company,booking FROM deliveries
 WHERE status='Accepted' AND action='CancelVisit' LIMIT 1;
 PERFORM set_config('app.tenant_id',company::text,true);
 UPDATE deliveries SET status='Suppressed' WHERE tenant_id=company;
 UPDATE visits SET status='Booked',starts_at=now()+interval '10 days',ends_at=now()+interval '10 days 1 hour'
 WHERE tenant_id=company AND id=booking;
 UPDATE deliveries d SET status='Queued',due=now(),visit_version=v.version
 FROM visits v WHERE (v.tenant_id,v.id)=(company,booking)
 AND (d.tenant_id,d.visit_id)=(company,booking) AND d.action='BookVisit'
 RETURNING d.id,d.operation INTO STRICT message,op;
 IF NOT EXISTS(SELECT FROM next_mail() WHERE event_id=message AND NOT poll) THEN
   RAISE EXCEPTION 'expected eligible mail before outage';
 END IF;
 PERFORM finish_mail(op,'Submitted');
 UPDATE deliveries SET due=now() WHERE tenant_id=company AND id=message;
 IF NOT EXISTS(SELECT FROM next_mail() WHERE event_id=message AND operation_id=op AND poll AND address='' AND body='') THEN
   RAISE EXCEPTION 'ambiguous operation must only poll';
 END IF;
 UPDATE deliveries SET status='Queued' WHERE tenant_id=company AND id=message;
 UPDATE customers SET preference='WhatsApp' WHERE tenant_id=company;
 IF EXISTS(SELECT FROM next_mail()) THEN RAISE EXCEPTION 'wrong channel'; END IF;
 IF NOT EXISTS(SELECT FROM deliveries WHERE tenant_id=company AND id=message AND status='Follow up')
 THEN RAISE EXCEPTION 'channel change must prevent email'; END IF;
 UPDATE customers SET preference='Email' WHERE tenant_id=company;
 UPDATE deliveries SET status='Queued' WHERE tenant_id=company AND id=message;
 UPDATE visits SET starts_at=now()-interval '2 hours',ends_at=now()-interval '1 hour'
 WHERE tenant_id=company AND id=booking;
 PERFORM next_mail();
 IF NOT EXISTS(SELECT FROM deliveries WHERE tenant_id=company AND id=message AND status='Suppressed')
 OR EXISTS(SELECT FROM next_mail()) THEN RAISE EXCEPTION 'expired reminder eligible'; END IF;
END $$;
ROLLBACK;

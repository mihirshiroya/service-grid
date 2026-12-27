CREATE POLICY monitor ON gateway_events FOR SELECT TO sg_migrate
 USING(tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
CREATE INDEX gateway_recent ON gateway_events(tenant_id,recorded);
CREATE INDEX settlement_reference ON settlements(tenant_id,reference);
ALTER FUNCTION operational_alarms() RENAME TO core_alarms;
REVOKE ALL ON FUNCTION core_alarms() FROM sg_runtime;
CREATE FUNCTION operational_alarms() RETURNS TABLE(issue text)
 LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT issue FROM core_alarms()
 UNION ALL SELECT 'settlement-mismatch' WHERE EXISTS(
   SELECT FROM gateway_events g LEFT JOIN settlements s
     ON (s.tenant_id,s.reference)=(g.tenant_id,g.entity)
     AND s.kind=CASE g.kind WHEN 'payment.captured' THEN 'Payment'
       WHEN 'refund.processed' THEN 'Refund' WHEN 'refund.failed' THEN 'Failed' END
   WHERE g.tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid
     AND (s.amount*100<>g.amount_paise OR (s.id IS NULL AND g.recorded<now()-interval '1 day')))
$$;
REVOKE ALL ON FUNCTION operational_alarms() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION operational_alarms() TO sg_runtime;

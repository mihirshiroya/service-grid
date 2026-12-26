CREATE FUNCTION operational_alarms() RETURNS TABLE(issue text)
 LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 WITH scope AS (SELECT nullif(current_setting('app.tenant_id',true),'')::uuid AS company)
 SELECT 'isolation' WHERE EXISTS (
 SELECT FROM pg_class c JOIN pg_attribute a ON a.attrelid=c.oid
 WHERE c.relnamespace='public'::regnamespace AND c.relkind IN ('r','p')
 AND a.attname='tenant_id' AND NOT (c.relrowsecurity AND c.relforcerowsecurity))
 UNION ALL SELECT 'pending-event' WHERE EXISTS(
 SELECT FROM company_outbox o JOIN company_events e USING(tenant_id,id),scope
 WHERE o.tenant_id=company AND processed_at IS NULL AND occurred_at<now()-interval '10 minutes')
 UNION ALL SELECT 'inventory' WHERE EXISTS(
 SELECT FROM stock,scope WHERE tenant_id=company AND (on_hand<reserved OR reserved<0 OR frozen))
 UNION ALL SELECT 'refund-mismatch' WHERE EXISTS(
 SELECT FROM settlements r LEFT JOIN settlements h ON (r.tenant_id,r.parent)=(h.tenant_id,h.id),scope
 WHERE r.tenant_id=company AND r.kind='Refund' AND
 (h.kind IS DISTINCT FROM 'Reserve' OR r.bill_id<>h.bill_id OR r.amount<>h.amount))
$$;
REVOKE ALL ON FUNCTION operational_alarms() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION operational_alarms() TO sg_runtime;

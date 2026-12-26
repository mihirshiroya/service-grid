CREATE INDEX report_open ON tickets(tenant_id,opened);
CREATE INDEX report_history ON ticket_entries(tenant_id,ticket_id,recorded);
CREATE INDEX report_money_date ON settlements(tenant_id,recorded);
CREATE INDEX report_issued ON bills(tenant_id,recorded) WHERE number IS NOT NULL;
CREATE VIEW report_money WITH(security_invoker=true) AS
 SELECT tenant_id,id,recorded,'net-billed' AS metric,'Issue' AS label,taxable AS amount FROM bills WHERE number IS NOT NULL
 UNION ALL SELECT tenant_id,id,recorded,CASE WHEN kind='Credit' THEN 'net-billed' ELSE 'cash' END,kind,
 CASE kind WHEN 'Credit' THEN -taxable WHEN 'Refund' THEN -amount ELSE amount END
 FROM settlements WHERE kind IN ('Payment','Credit','Refund');
CREATE VIEW report_visits WITH(security_invoker=true) AS
 SELECT v.tenant_id,v.id,v.ticket_id,v.technician_id,s.status,s.recorded,
 extract(epoch from s.recorded-o.recorded)/60 AS minutes,
 row_number() OVER(PARTITION BY v.tenant_id,v.ticket_id ORDER BY s.recorded,v.id) AS ordinal
 FROM visits v JOIN field_steps s ON (s.tenant_id,s.visit_id)=(v.tenant_id,v.id)
 LEFT JOIN field_steps o ON (o.tenant_id,o.visit_id)=(v.tenant_id,v.id) AND o.status='On site'
 WHERE s.status IN ('Completed','Follow-up needed','No access') AND desk_allowed(v.tenant_id);
GRANT SELECT ON report_money,report_visits TO sg_runtime;
CREATE FUNCTION report_zone() RETURNS text LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT timezone FROM company_settings WHERE tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid
 AND EXISTS(SELECT FROM memberships m JOIN identities i ON i.id=m.identity_id WHERE m.active AND m.role IN ('Administrator','Accountant','Manager'))
$$;
REVOKE ALL ON FUNCTION report_zone() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION report_zone() TO sg_runtime;

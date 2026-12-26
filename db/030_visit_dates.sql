CREATE OR REPLACE VIEW report_visits WITH(security_invoker=true) AS
 SELECT v.tenant_id,v.id,v.ticket_id,v.technician_id,s.status,coalesce(s.finished_at,s.recorded) AS recorded,
 extract(epoch from coalesce(s.finished_at,s.recorded)-o.recorded)/60 AS minutes,
 row_number() OVER(PARTITION BY v.tenant_id,v.ticket_id ORDER BY coalesce(s.finished_at,s.recorded),v.id) AS ordinal,s.recorded AS submitted
 FROM visits v JOIN field_steps s ON (s.tenant_id,s.visit_id)=(v.tenant_id,v.id)
 LEFT JOIN field_steps o ON (o.tenant_id,o.visit_id)=(v.tenant_id,v.id) AND o.status='On site'
 WHERE s.status IN ('Completed','Follow-up needed','No access') AND desk_allowed(v.tenant_id);

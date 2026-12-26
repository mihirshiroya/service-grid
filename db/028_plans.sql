CREATE TABLE plans(
 tenant_id uuid,id uuid,customer_id uuid NOT NULL,site_id uuid NOT NULL,
 starts date NOT NULL,ends date NOT NULL,months int NOT NULL CHECK(months>0),
 lead_days int NOT NULL CHECK(lead_days>=0),description text NOT NULL,
 generated int NOT NULL DEFAULT 0,paused boolean NOT NULL DEFAULT false,
 PRIMARY KEY(tenant_id,id), FOREIGN KEY(tenant_id,customer_id) REFERENCES customers(tenant_id,id),
 FOREIGN KEY(tenant_id,site_id) REFERENCES sites(tenant_id,id));
CREATE TABLE occurrences(
 tenant_id uuid,id uuid,plan_id uuid NOT NULL,due date NOT NULL,
 PRIMARY KEY(tenant_id,id), UNIQUE(tenant_id,plan_id,due),
 FOREIGN KEY(tenant_id,id) REFERENCES tickets(tenant_id,id),
 FOREIGN KEY(tenant_id,plan_id) REFERENCES plans(tenant_id,id));
CREATE TABLE sla_alerts(
 tenant_id uuid,id uuid DEFAULT gen_random_uuid(),ticket_id uuid NOT NULL,
 target text NOT NULL,stage text NOT NULL,recorded timestamptz NOT NULL DEFAULT now(),
 PRIMARY KEY(tenant_id,id), UNIQUE(tenant_id,ticket_id,target,stage),
 FOREIGN KEY(tenant_id,ticket_id) REFERENCES tickets(tenant_id,id));
DO $$ DECLARE t text; BEGIN
 FOREACH t IN ARRAY ARRAY['plans','occurrences','sla_alerts'] LOOP
 EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY',t);
 EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY',t);
 EXECUTE format('CREATE POLICY desk ON %I TO sg_runtime USING(desk_allowed(tenant_id))',t);
 END LOOP;
END $$;
GRANT SELECT ON plans,occurrences,sla_alerts TO sg_runtime;
GRANT INSERT ON plans,occurrences TO sg_runtime;
GRANT UPDATE(generated,paused) ON plans TO sg_runtime;
CREATE POLICY scan_deadlines ON tickets FOR SELECT TO sg_migrate USING(tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
CREATE POLICY record_alert ON sla_alerts TO sg_migrate USING(tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
CREATE FUNCTION check_deadlines() RETURNS void LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 INSERT INTO sla_alerts(tenant_id,ticket_id,target,stage)
 SELECT tenant_id,id,target,CASE WHEN now()>=deadline THEN 'Breach' ELSE 'Warning' END
 FROM tickets CROSS JOIN LATERAL (VALUES ('Response',warn_at,response_due),('Resolution',resolution_warn,resolution_due)) d(target,warning,deadline)
 WHERE tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid AND state NOT IN ('Resolved','Closed','Canceled')
 AND (target='Resolution' OR responded IS NULL) AND now()>=warning ON CONFLICT DO NOTHING
$$;
REVOKE ALL ON FUNCTION check_deadlines() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION check_deadlines() TO sg_runtime;

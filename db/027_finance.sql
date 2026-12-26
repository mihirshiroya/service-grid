CREATE FUNCTION finance_allowed(company uuid) RETURNS boolean LANGUAGE sql STABLE AS $$
 SELECT company=nullif(current_setting('app.tenant_id',true),'')::uuid AND EXISTS(
 SELECT FROM memberships WHERE active AND tenant_id=company AND role IN ('Accountant','Administrator'))
$$;
CREATE POLICY finance_retries ON desk_requests TO sg_runtime USING (finance_allowed(tenant_id) AND actor IN (SELECT id FROM memberships));

CREATE TABLE bills(
 tenant_id uuid NOT NULL,id uuid NOT NULL,ticket_id uuid NOT NULL,actor uuid NOT NULL,
 draft_id uuid,series text NOT NULL,financial_year text NOT NULL,number bigint,
 snapshot text NOT NULL, taxable numeric(16,2) NOT NULL,central numeric(16,2) NOT NULL,
 state_tax numeric(16,2) NOT NULL,integrated numeric(16,2) NOT NULL,
 currency text NOT NULL CHECK(currency='INR'), recorded timestamptz NOT NULL,due date NOT NULL,
 PRIMARY KEY(tenant_id,id),UNIQUE(tenant_id,financial_year,series,number),UNIQUE(tenant_id,draft_id),
 FOREIGN KEY(tenant_id,actor) REFERENCES memberships(tenant_id,id),
 FOREIGN KEY(tenant_id,ticket_id) REFERENCES tickets(tenant_id,id),
 FOREIGN KEY(tenant_id,draft_id) REFERENCES bills(tenant_id,id),
 CHECK((draft_id IS NULL)=(number IS NULL)),CHECK(taxable>0 AND central>=0 AND state_tax>=0 AND integrated>=0)
);
CREATE UNIQUE INDEX ticket_billed_once ON bills(tenant_id,ticket_id) WHERE number IS NOT NULL;
CREATE TABLE settlements(
 tenant_id uuid NOT NULL,id uuid NOT NULL,bill_id uuid NOT NULL,actor uuid NOT NULL,parent uuid,kind text NOT NULL,
 amount numeric(16,2) NOT NULL CHECK(amount>0),taxable numeric(16,2) NOT NULL DEFAULT 0,
 reference text NOT NULL,reason text NOT NULL,recorded timestamptz NOT NULL,
 PRIMARY KEY(tenant_id,id),UNIQUE(tenant_id,kind,reference),
 FOREIGN KEY(tenant_id,bill_id) REFERENCES bills(tenant_id,id),
 FOREIGN KEY(tenant_id,actor) REFERENCES memberships(tenant_id,id),
 FOREIGN KEY(tenant_id,parent) REFERENCES settlements(tenant_id,id),
 CHECK(kind IN ('Payment','Credit','Reserve','Refund','Failed'))
);
CREATE UNIQUE INDEX unique_refund_result ON settlements(tenant_id,parent) WHERE kind IN ('Refund','Failed');
DO $$
DECLARE t text;
BEGIN
 FOREACH t IN ARRAY ARRAY['bills','settlements'] LOOP
  EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('CREATE POLICY finance ON %I TO sg_runtime USING(finance_allowed(tenant_id))',t);
  EXECUTE format('CREATE POLICY manage ON %I TO sg_migrate USING(tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',t);
  EXECUTE format('GRANT SELECT,INSERT ON %I TO sg_runtime',t);
 END LOOP;
END $$;
CREATE FUNCTION finance_event(kind text,entity uuid) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE actor uuid;
BEGIN
 SELECT m.id INTO actor FROM memberships m JOIN identities i ON i.id=m.identity_id
 WHERE m.active AND m.role IN ('Administrator','Accountant');
 IF actor IS NULL THEN RAISE insufficient_privilege; END IF;
 PERFORM record_event(actor,kind,jsonb_build_object('id',entity));
END $$;

CREATE FUNCTION billing_queue() RETURNS TABLE(job uuid,ref text,source text,zone text)
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT t.id,t.reference,jsonb_build_object('supplier',p.legal_name,'branding',p.accent,'recipient',c.name,
 'address',c.billing,'reference',t.reference,'lines',(
 SELECT jsonb_agg(line ORDER BY line->>'source') FROM (
 SELECT jsonb_build_object('source',f.id,'kind','Labour minutes','quantity',f.minutes,'visit',v.id) AS line
 FROM field_steps f JOIN visits v ON (v.tenant_id,v.id)=(f.tenant_id,f.visit_id)
 WHERE v.ticket_id=t.id AND f.status IN ('Completed','Follow-up needed','No access')
 UNION ALL
 SELECT jsonb_build_object('source',l.id,'kind',s.sku,'quantity',-l.units-coalesce((SELECT sum(r.units) FROM stock_moves r WHERE r.original=l.id AND r.kind='Return'),0),
 'visit',l.visit_id,'price',s.price,'taxClass',s.tax_class)
 FROM stock_moves l JOIN stock s ON s.id=l.stock_id WHERE l.ticket_id=t.id AND l.kind='Consume'
 ) lines))::text,p.timezone
 FROM tickets t JOIN customers c ON c.id=t.customer_id JOIN company_settings p ON p.tenant_id=t.tenant_id
 WHERE EXISTS(SELECT FROM memberships m JOIN identities i ON i.id=m.identity_id WHERE m.active AND m.role IN ('Administrator','Accountant'))
 AND t.state IN ('Resolved','Closed') AND NOT EXISTS(SELECT FROM bills b WHERE b.ticket_id=t.id AND b.number IS NOT NULL)
$$;
CREATE FUNCTION protect_billed_return() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
BEGIN
 IF NEW.kind='Return' AND EXISTS(SELECT FROM bills WHERE ticket_id=NEW.ticket_id AND number IS NOT NULL)
 THEN RAISE EXCEPTION 'Finance review required' USING ERRCODE='23514'; END IF;
 RETURN NEW;
END $$;
CREATE TRIGGER billed_return BEFORE INSERT ON stock_moves FOR EACH ROW EXECUTE FUNCTION protect_billed_return();
REVOKE ALL ON FUNCTION finance_event(text,uuid),billing_queue(),protect_billed_return() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION finance_event(text,uuid),billing_queue() TO sg_runtime;

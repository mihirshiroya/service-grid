CREATE TABLE stock (
 tenant_id uuid NOT NULL REFERENCES companies(tenant_id), id uuid NOT NULL,
 sku text NOT NULL, warehouse text NOT NULL, unit text NOT NULL, price numeric(16,2) NOT NULL CHECK(price>=0),
 tax_class text NOT NULL, active boolean NOT NULL, threshold integer NOT NULL CHECK(threshold>=0),
 on_hand integer NOT NULL DEFAULT 0, reserved integer NOT NULL DEFAULT 0, frozen boolean NOT NULL DEFAULT false,
 low boolean NOT NULL DEFAULT false, version bigint NOT NULL DEFAULT 1,
 CHECK(on_hand>=reserved AND reserved>=0),PRIMARY KEY(tenant_id,id),UNIQUE(tenant_id,warehouse,sku)
);
CREATE TABLE stock_moves(
 tenant_id uuid NOT NULL,id uuid NOT NULL,stock_id uuid NOT NULL,actor uuid NOT NULL,
 kind text NOT NULL,units integer NOT NULL,held integer NOT NULL,reason text NOT NULL,
 ticket_id uuid,visit_id uuid,original uuid,review_at timestamptz,recorded timestamptz NOT NULL DEFAULT clock_timestamp(),
 PRIMARY KEY(tenant_id,id),
 FOREIGN KEY(tenant_id,stock_id) REFERENCES stock(tenant_id,id),
 FOREIGN KEY(tenant_id,actor) REFERENCES memberships(tenant_id,id),
 FOREIGN KEY(tenant_id,ticket_id) REFERENCES tickets(tenant_id,id),
 FOREIGN KEY(tenant_id,visit_id) REFERENCES visits(tenant_id,id),
 FOREIGN KEY(tenant_id,original) REFERENCES stock_moves(tenant_id,id)
);
CREATE UNIQUE INDEX stock_receipt ON stock_moves(tenant_id,stock_id,lower(reason)) WHERE kind IN ('Opening','Receive');
CREATE UNIQUE INDEX stock_open ON stock_moves(tenant_id,stock_id) WHERE kind='Opening';
CREATE UNIQUE INDEX stock_undo ON stock_moves(tenant_id,original) WHERE kind='Reverse';
CREATE INDEX stock_hold ON stock_moves(tenant_id,ticket_id,stock_id);
DO $$
DECLARE t text;
BEGIN
 FOREACH t IN ARRAY ARRAY['stock','stock_moves'] LOOP
  EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY',t);
  EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY',t);
  EXECUTE format('CREATE POLICY manage ON %I TO sg_migrate USING (tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',t);
  EXECUTE format('CREATE POLICY desk ON %I FOR SELECT TO sg_runtime USING(desk_allowed(tenant_id))',t);
  EXECUTE format('GRANT SELECT ON %I TO sg_runtime',t);
 END LOOP;
END $$;

CREATE FUNCTION apply_stock() RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog,public AS $$
DECLARE previous stock%ROWTYPE; warning boolean;
BEGIN
 SELECT * INTO STRICT previous FROM stock WHERE id=NEW.stock_id FOR UPDATE;
 IF previous.frozen THEN RAISE EXCEPTION 'Frozen' USING ERRCODE='23514'; END IF;
 warning:=previous.on_hand+NEW.units-previous.reserved-NEW.held<=previous.threshold;
 UPDATE stock SET on_hand=on_hand+NEW.units,reserved=reserved+NEW.held,low=warning,version=version+1 WHERE id=NEW.stock_id;
 IF warning AND NOT previous.low THEN
  PERFORM record_event(NEW.actor,'LowStock',jsonb_build_object('id',NEW.stock_id));
 END IF;
 RETURN NEW;
END $$;
CREATE TRIGGER stock_balance BEFORE INSERT ON stock_moves FOR EACH ROW EXECUTE FUNCTION apply_stock();

CREATE FUNCTION stock_command(key_id uuid, payload jsonb, visit uuid) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE
 who uuid; access_role text; company uuid; item stock%ROWTYPE; dest stock%ROWTYPE; prior stock_moves%ROWTYPE;
 action text:=payload->>'Kind'; amount int:=(payload->>'Quantity')::integer;
 source_id uuid:=(payload->>'StockId')::uuid; target uuid:=(payload->>'Target')::uuid;
 ticket uuid:=(payload->>'TicketId')::uuid; reason_text text:=btrim(coalesce(payload->>'Reason',''));
 delta int:=0; hold int:=0; review timestamptz:=(payload->>'ReviewAt')::timestamptz;
BEGIN
 SELECT m.id,m.role,m.tenant_id INTO who,access_role,company FROM memberships m JOIN identities i ON i.id=m.identity_id WHERE m.active;
 IF who IS NULL THEN RETURN 403; END IF;
 IF action='Consume' THEN
  IF access_role<>'Technician' THEN RETURN 403; END IF;
  SELECT ticket_id INTO ticket FROM visits WHERE id=visit AND technician_id=who AND status='On site' AND reassign_reason IS NULL FOR UPDATE;
  IF NOT FOUND THEN RETURN 404; END IF;
 ELSIF access_role NOT IN ('Manager','Administrator') OR visit IS NOT NULL THEN RETURN 403;
 END IF;
 IF action='Create' THEN
  IF EXISTS(SELECT FROM stock WHERE sku=payload->>'Sku' AND (unit<>payload->>'Unit' OR price<>(payload->>'Price')::numeric OR tax_class<>payload->>'TaxClass')) THEN RETURN 409; END IF;
  INSERT INTO stock(tenant_id,id,sku,warehouse,unit,price,tax_class,threshold,active)
   VALUES(company,key_id,payload->>'Sku',payload->>'Warehouse',payload->>'Unit',(payload->>'Price')::numeric,
   payload->>'TaxClass',(payload->>'Threshold')::int,true);
  RETURN 200;
 END IF;
 PERFORM id FROM stock WHERE id IN (source_id,target) ORDER BY id FOR UPDATE;
 SELECT * INTO item FROM stock WHERE id=source_id;
 IF NOT FOUND THEN RETURN 404; END IF;
 IF item.frozen THEN RETURN 409; END IF;
 IF action IN ('Activate','Deactivate') THEN
  IF item.version IS DISTINCT FROM (payload->>'Version')::bigint THEN RETURN 412; END IF;
  UPDATE stock SET active=action='Activate',version=version+1 WHERE id=source_id;
  RETURN 200;
 END IF;
 IF amount IS NULL OR amount<=0 OR reason_text='' THEN RETURN 400; END IF;
 IF NOT item.active AND action NOT IN ('Release','Return','Reverse') THEN RETURN 409; END IF;
 IF action IN ('Reserve','Release','Consume') THEN
  IF NOT EXISTS(SELECT FROM tickets WHERE id=ticket AND state NOT IN ('Canceled','Resolved','Closed')) THEN RETURN 404; END IF;
  IF action='Reserve' THEN
   IF review IS NULL OR review<=now() OR NOT isfinite(review) THEN RETURN 400; END IF;
   hold:=amount;
  ELSE
   IF (SELECT coalesce(sum(held),0) FROM stock_moves WHERE stock_id=source_id AND ticket_id=ticket)<amount THEN RETURN 409; END IF;
   hold:=-amount;
   IF action='Consume' THEN delta:=-amount; END IF;
  END IF;
 ELSE
  ticket:=NULL;
  CASE action
  WHEN 'Opening','Receive','Increase' THEN delta:=amount;
  WHEN 'Decrease' THEN delta:=-amount;
  WHEN 'Transfer' THEN
   SELECT * INTO dest FROM stock WHERE id=target AND id<>source_id AND sku=item.sku AND active;
   IF NOT FOUND THEN RETURN 404; END IF;
   delta:=-amount;
  WHEN 'Return','Reverse' THEN
   SELECT * INTO prior FROM stock_moves WHERE id=target AND stock_id=source_id;
   IF NOT FOUND THEN RETURN 404; END IF;
   IF action='Return' THEN
    IF prior.kind<>'Consume' OR amount+(SELECT coalesce(sum(units),0) FROM stock_moves WHERE original=target AND kind='Return')> -prior.units THEN RETURN 409; END IF;
    ticket:=prior.ticket_id;delta:=amount;
   ELSE
    IF prior.kind NOT IN ('Opening','Receive','Increase','Decrease') OR abs(prior.units)<>amount THEN RETURN 409; END IF;
    delta:=-prior.units;
   END IF;
  ELSE RETURN 400;
  END CASE;
 END IF;
 INSERT INTO stock_moves(tenant_id,id,stock_id,actor,kind,units,held,reason,ticket_id,visit_id,original,review_at)
 VALUES(company,key_id,source_id,who,action,delta,hold,reason_text,ticket,visit,prior.id,CASE WHEN hold>0 THEN review END);
 IF action='Transfer' THEN
  INSERT INTO stock_moves(tenant_id,id,stock_id,actor,kind,units,held,reason,original)
  VALUES(company,gen_random_uuid(),target,who,'Transfer in',amount,0,reason_text,key_id);
 END IF;
 IF action='Consume' THEN PERFORM record_event(who,'Consume',jsonb_build_object('id',key_id)); END IF;
 RETURN 200;
EXCEPTION WHEN unique_violation OR check_violation OR numeric_value_out_of_range THEN RETURN 409;
END $$;

CREATE FUNCTION release_stock() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
BEGIN
 IF NEW.state IN ('Resolved','Canceled') AND OLD.state<>NEW.state THEN
  INSERT INTO stock_moves(tenant_id,id,stock_id,actor,kind,units,held,reason,ticket_id)
  SELECT NEW.tenant_id,gen_random_uuid(),s.stock_id,m.id,'Release',0,-sum(s.held),NEW.state,NEW.id
  FROM stock_moves s CROSS JOIN memberships m JOIN identities i ON i.id=m.identity_id
  WHERE s.ticket_id=NEW.id AND m.active GROUP BY s.stock_id,m.id HAVING sum(s.held)>0 ORDER BY s.stock_id;
 END IF;
 RETURN NEW;
END $$;
CREATE TRIGGER release_stock AFTER UPDATE OF state ON tickets FOR EACH ROW EXECUTE FUNCTION release_stock();

CREATE FUNCTION reconcile_stock() RETURNS int LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE n int;
BEGIN
 PERFORM pg_advisory_xact_lock(hashtextextended(current_setting('app.tenant_id'),0));
 UPDATE stock s SET frozen=true WHERE NOT frozen AND (on_hand,reserved) IS DISTINCT FROM
 (SELECT ROW(coalesce(sum(units),0)::int,coalesce(sum(held),0)::int) FROM stock_moves WHERE stock_id=s.id);
 GET DIAGNOSTICS n=ROW_COUNT; RETURN n;
END $$;
REVOKE ALL ON FUNCTION stock_command(uuid,jsonb,uuid),reconcile_stock(),apply_stock(),release_stock() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION stock_command(uuid,jsonb,uuid),reconcile_stock() TO sg_runtime;

CREATE FUNCTION assigned_parts(job uuid) RETURNS TABLE(item uuid,sku text,warehouse text,quantity bigint)
LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT s.id,s.sku,s.warehouse,sum(l.held) FROM visits v
 JOIN memberships m ON (m.tenant_id,m.id)=(v.tenant_id,v.technician_id)
 JOIN identities i ON i.id=m.identity_id
 JOIN stock_moves l ON (l.tenant_id,l.ticket_id)=(v.tenant_id,v.ticket_id)
 JOIN stock s ON (s.tenant_id,s.id)=(l.tenant_id,l.stock_id)
 WHERE m.active AND m.role='Technician' AND v.id=job AND v.status='On site' AND v.reassign_reason IS NULL
 GROUP BY s.id,s.sku,s.warehouse HAVING sum(l.held)>0
$$;
REVOKE ALL ON FUNCTION assigned_parts(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION assigned_parts(uuid) TO sg_runtime;

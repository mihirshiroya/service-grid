CREATE TABLE IF NOT EXISTS deliveries (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    visit_id uuid NOT NULL,
    visit_version bigint NOT NULL,
    recipient text NOT NULL,
    action text NOT NULL,
    status text NOT NULL CHECK(status IN ('Queued','Follow up','Suppressed','Failed','Submitted','Accepted','Unknown')),
    attempts int NOT NULL DEFAULT 0,
    due timestamptz NOT NULL DEFAULT now(),
    operation uuid NOT NULL DEFAULT gen_random_uuid(),
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    version bigint NOT NULL DEFAULT 1,
    PRIMARY KEY(tenant_id,id),
    FOREIGN KEY(tenant_id,id) REFERENCES company_events(tenant_id,id),
    FOREIGN KEY(tenant_id,visit_id) REFERENCES visits(tenant_id,id)
);
ALTER TABLE deliveries ENABLE ROW LEVEL SECURITY;
ALTER TABLE deliveries FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS manage ON deliveries;
CREATE POLICY manage ON deliveries TO sg_migrate USING
    (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
DROP POLICY IF EXISTS review ON deliveries;
CREATE POLICY review ON deliveries FOR SELECT TO sg_runtime USING(desk_allowed(tenant_id));
GRANT SELECT ON deliveries TO sg_runtime;
CREATE INDEX IF NOT EXISTS delivery_due ON deliveries(tenant_id,due) WHERE status IN ('Queued','Submitted');

CREATE OR REPLACE FUNCTION schedule_delivery() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
BEGIN
    IF NEW.action IN ('BookVisit','MoveVisit','CancelVisit') THEN
        UPDATE deliveries SET status='Suppressed',version=version+1
            WHERE visit_id=(NEW.details->>'id')::uuid AND status IN ('Queued','Follow up','Failed');
        INSERT INTO deliveries(tenant_id,id,visit_id,visit_version,recipient,action,status)
            SELECT NEW.tenant_id,NEW.id,v.id,v.version,c.email,NEW.action,
                CASE WHEN c.preference='Email' AND c.email<>'' THEN 'Queued' ELSE 'Follow up' END
            FROM visits v JOIN tickets t ON (t.tenant_id,t.id)=(v.tenant_id,v.ticket_id)
                JOIN customers c ON (c.tenant_id,c.id)=(t.tenant_id,t.customer_id)
            WHERE v.id=(NEW.details->>'id')::uuid AND v.tenant_id=NEW.tenant_id;
    END IF;
    RETURN NEW;
END $$;
REVOKE ALL ON FUNCTION schedule_delivery() FROM PUBLIC;
DROP TRIGGER IF EXISTS queue_mail ON company_events;
CREATE TRIGGER queue_mail AFTER INSERT ON company_events FOR EACH ROW EXECUTE FUNCTION schedule_delivery();

CREATE OR REPLACE FUNCTION retry_delivery(target uuid,expected bigint) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE d deliveries%ROWTYPE;
BEGIN
    IF NOT EXISTS(SELECT FROM memberships m JOIN identities i ON i.id=m.identity_id
        WHERE m.active AND m.role IN ('Administrator','Manager')) THEN RETURN 403; END IF;
    SELECT * INTO d FROM deliveries WHERE id=target FOR UPDATE;
    IF NOT FOUND THEN RETURN 404; END IF;
    IF expected<>d.version THEN RETURN 412; END IF;
    IF d.status NOT IN ('Failed','Follow up') THEN RETURN 409; END IF;
    UPDATE deliveries SET status='Queued',attempts=0,due=now(),operation=gen_random_uuid(),version=version+1 WHERE id=target;
    RETURN 200;
END $$;

-- Called within a short transaction holding the visit lock through provider submission.
CREATE OR REPLACE FUNCTION next_mail() RETURNS TABLE(event_id uuid,operation_id uuid,address text,
    subject text,body text,poll boolean)
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE d deliveries%ROWTYPE; v visits%ROWTYPE; customer customers%ROWTYPE; profile company_settings%ROWTYPE;
BEGIN
    SELECT j.* INTO v FROM visits j JOIN deliveries q ON (q.tenant_id,q.visit_id)=(j.tenant_id,j.id)
        WHERE q.status IN ('Queued','Submitted') AND q.due<=now()
        ORDER BY q.due,q.id LIMIT 1 FOR UPDATE OF j SKIP LOCKED;
    IF NOT FOUND THEN RETURN; END IF;
    SELECT * INTO d FROM deliveries WHERE visit_id=v.id AND status IN ('Queued','Submitted')
        AND due<=now() ORDER BY due,id LIMIT 1 FOR UPDATE;
    IF NOT FOUND THEN RETURN; END IF;
    IF d.status='Submitted' THEN RETURN QUERY SELECT d.id,d.operation,'','','',true; RETURN; END IF;
    IF v.version<>d.visit_version OR v.reassign_reason IS NOT NULL THEN
        UPDATE deliveries SET status='Suppressed',version=version+1 WHERE id=d.id;
        RETURN;
    END IF;
    SELECT c.* INTO STRICT customer FROM customers c JOIN tickets t ON (c.tenant_id,c.id)=(t.tenant_id,t.customer_id)
        WHERE t.id=v.ticket_id;
    SELECT * INTO STRICT profile FROM company_settings;
    IF customer.preference<>'Email' OR customer.archived OR customer.email='' OR customer.email<>d.recipient
        OR coalesce(profile.support,'')='' THEN
        UPDATE deliveries SET status='Follow up',version=version+1 WHERE id=d.id;
        RETURN;
    END IF;
    RETURN QUERY SELECT d.id,d.operation,d.recipient,
        CASE d.action WHEN 'BookVisit' THEN 'Visit booked' WHEN 'MoveVisit' THEN 'Visit rescheduled' ELSE 'Visit canceled' END,
        concat_ws(E'\n',profile.legal_name,
            to_char(v.starts_at AT TIME ZONE profile.timezone,'YYYY-MM-DD HH24:MI')||' – '||
            to_char(v.ends_at AT TIME ZONE profile.timezone,'YYYY-MM-DD HH24:MI')||' '||profile.timezone,
            'Contact: '||profile.support),false;
END $$;

CREATE OR REPLACE FUNCTION finish_mail(sender_id uuid,outcome text) RETURNS void
LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
    UPDATE deliveries SET attempts=attempts+1,version=version+1,
        status=CASE WHEN outcome='Queued' AND attempts>=7 THEN 'Failed'
                    WHEN outcome='Submitted' AND attempts>=30 THEN 'Unknown' ELSE outcome END,
        due=now()+make_interval(secs=>power(2,least(attempts+1,8)))
    WHERE operation=sender_id AND status IN ('Queued','Submitted')
$$;
REVOKE ALL ON FUNCTION retry_delivery(uuid,bigint),next_mail(),finish_mail(uuid,text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION retry_delivery(uuid,bigint),next_mail(),finish_mail(uuid,text) TO sg_runtime;

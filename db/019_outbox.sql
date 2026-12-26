ALTER TABLE company_outbox ADD COLUMN IF NOT EXISTS lease uuid;
ALTER TABLE company_outbox ADD COLUMN IF NOT EXISTS available_at timestamptz NOT NULL DEFAULT now();
ALTER TABLE company_outbox ADD COLUMN IF NOT EXISTS attempts integer NOT NULL DEFAULT 0;
ALTER TABLE company_outbox ADD COLUMN IF NOT EXISTS dead_at timestamptz;
CREATE INDEX IF NOT EXISTS outbox_due ON company_outbox(tenant_id,available_at,id)
    WHERE processed_at IS NULL AND dead_at IS NULL;

CREATE TABLE IF NOT EXISTS inbox (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL DEFAULT gen_random_uuid(),
    position bigint GENERATED ALWAYS AS IDENTITY,
    recipient uuid NOT NULL,
    event_id uuid NOT NULL,
    message text NOT NULL,
    created_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY(tenant_id,id),
    UNIQUE(tenant_id,recipient,event_id),
    FOREIGN KEY(tenant_id,event_id) REFERENCES company_events(tenant_id,id),
    FOREIGN KEY(tenant_id,recipient) REFERENCES memberships(tenant_id,id)
);
ALTER TABLE inbox ENABLE ROW LEVEL SECURITY;
ALTER TABLE inbox FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS manage ON inbox;
CREATE POLICY manage ON inbox TO sg_migrate USING
    (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
DROP POLICY IF EXISTS personal ON inbox;
CREATE POLICY personal ON inbox FOR SELECT TO sg_runtime USING(own_shift(tenant_id,recipient));
GRANT SELECT ON inbox TO sg_runtime;

CREATE OR REPLACE FUNCTION claim_event() RETURNS TABLE(event_id uuid,token uuid)
LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
    UPDATE company_outbox o SET lease=gen_random_uuid(),available_at=clock_timestamp()+interval '60 seconds',attempts=attempts+1
    WHERE (tenant_id,id)=(SELECT q.tenant_id,q.id FROM company_outbox q
        WHERE q.processed_at IS NULL AND q.dead_at IS NULL AND q.available_at<=now()
        ORDER BY q.available_at,q.id LIMIT 1 FOR UPDATE SKIP LOCKED)
    RETURNING o.id,o.lease
$$;

CREATE OR REPLACE FUNCTION fail_event(target uuid, token uuid, permanent boolean) RETURNS void
LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
    UPDATE company_outbox SET lease=NULL,
        available_at=now()+make_interval(secs=>power(2,least(attempts,10))),
        dead_at=CASE WHEN permanent OR attempts>=8 THEN now() END
    WHERE id=target AND lease=token AND available_at>now() AND processed_at IS NULL
$$;

CREATE OR REPLACE FUNCTION publish_event(target uuid, token uuid) RETURNS boolean
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE
    event company_events%ROWTYPE;
    recipient_id uuid;
BEGIN
    -- Serialize cursor allocation with commit for this tenant.
    PERFORM pg_advisory_xact_lock(hashtextextended(current_setting('app.tenant_id'),1));
    SELECT e.* INTO event FROM company_outbox o JOIN company_events e USING(tenant_id,id)
        WHERE o.id=target AND o.lease=token AND o.available_at>clock_timestamp()
        AND o.processed_at IS NULL AND o.dead_at IS NULL FOR UPDATE OF o;
    IF NOT FOUND THEN RETURN false; END IF;
    IF event.action IN ('BookVisit','MoveVisit','CancelVisit') THEN
        SELECT technician_id INTO recipient_id FROM visits WHERE id=(event.details->>'id')::uuid
            AND reassign_reason IS NULL AND version=(event.details->>'version')::bigint;
        IF FOUND THEN
            INSERT INTO inbox(tenant_id,recipient,event_id,message)
                VALUES(event.tenant_id,recipient_id,target,CASE event.action WHEN 'BookVisit' THEN 'New visit assigned'
                WHEN 'MoveVisit' THEN 'Visit rescheduled' ELSE 'Visit canceled' END)
                ON CONFLICT DO NOTHING;
        END IF;
    END IF;
    UPDATE company_outbox SET lease=NULL,processed_at=clock_timestamp() WHERE id=target AND lease=token;
    RETURN true;
END $$;

REVOKE ALL ON FUNCTION claim_event(),fail_event(uuid,uuid,boolean),publish_event(uuid,uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION claim_event(),fail_event(uuid,uuid,boolean),publish_event(uuid,uuid) TO sg_runtime;
CREATE OR REPLACE FUNCTION desk_event(kind text, entity uuid) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE actor uuid;
BEGIN
    SELECT m.id INTO actor FROM memberships m JOIN identities i ON m.identity_id=i.id
    WHERE m.active AND m.role IN ('Manager','Administrator');
    IF actor IS NULL THEN RAISE insufficient_privilege; END IF;
    PERFORM record_event(actor,kind,jsonb_build_object('id',entity,'version',CASE WHEN kind IN ('BookVisit','MoveVisit','CancelVisit') THEN (SELECT version FROM visits WHERE id=entity) END));
END $$;
REVOKE ALL ON FUNCTION desk_event(text,uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION desk_event(text,uuid) TO sg_runtime;

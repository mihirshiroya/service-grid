ALTER TABLE tickets DROP CONSTRAINT IF EXISTS tickets_state_check;
ALTER TABLE tickets ADD CONSTRAINT tickets_state_check CHECK
    (state IN ('New','Triaged','Scheduled','In progress','Waiting','Resolved','Closed','Canceled'));
ALTER TABLE tickets ADD COLUMN IF NOT EXISTS review_at timestamptz;
ALTER TABLE tickets ADD COLUMN IF NOT EXISTS proposed boolean NOT NULL DEFAULT false;
GRANT UPDATE(owner) ON tickets TO sg_runtime;
GRANT UPDATE(review_at,proposed) ON tickets TO sg_runtime;
DROP POLICY IF EXISTS field_update ON tickets;
CREATE POLICY field_update ON tickets FOR UPDATE TO sg_migrate USING
    (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
DROP POLICY IF EXISTS field_history ON ticket_entries;
CREATE POLICY field_history ON ticket_entries FOR INSERT TO sg_migrate WITH CHECK
    (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);

CREATE TABLE IF NOT EXISTS field_steps (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    visit_id uuid NOT NULL,
    actor uuid NOT NULL,
    status text NOT NULL,
    recorded timestamptz NOT NULL DEFAULT clock_timestamp(),
    summary text NOT NULL,
    minutes integer NOT NULL CHECK (minutes>=0),
    parts text NOT NULL,
    signed boolean NOT NULL,
    reason text NOT NULL,
    PRIMARY KEY(tenant_id,id),
    UNIQUE(tenant_id,visit_id,status),
    FOREIGN KEY(tenant_id,visit_id) REFERENCES visits(tenant_id,id),
    FOREIGN KEY(tenant_id,actor) REFERENCES memberships(tenant_id,id)
);
ALTER TABLE field_steps ENABLE ROW LEVEL SECURITY;
ALTER TABLE field_steps FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS field_insert ON field_steps;
CREATE POLICY field_insert ON field_steps FOR INSERT TO sg_migrate WITH CHECK
    (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
DROP POLICY IF EXISTS field_review ON field_steps;
CREATE POLICY field_review ON field_steps FOR SELECT TO sg_runtime USING (desk_allowed(tenant_id));
GRANT SELECT ON field_steps TO sg_runtime;

CREATE OR REPLACE FUNCTION field_change(target uuid, expected bigint, destination text, notes text,
    labour integer, used text, signoff boolean, why text, review timestamptz) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE
    v visits%ROWTYPE;
    t tickets%ROWTYPE;
    waiting boolean := destination IN ('Follow-up needed','No access');
    finished boolean := destination IN ('Follow-up needed','No access','Completed');
    kind text;
BEGIN
    SELECT j.* INTO v FROM visits j JOIN memberships m ON (m.tenant_id,m.id)=(j.tenant_id,j.technician_id)
      JOIN identities i ON i.id=m.identity_id
      WHERE j.id=target AND m.active AND m.role='Technician' AND j.reassign_reason IS NULL FOR UPDATE OF j;
    IF NOT FOUND THEN RETURN 404; END IF;
    IF v.version<>expected THEN RETURN 412; END IF;
    IF NOT ((v.status='Booked' AND destination='En route') OR
            (v.status='En route' AND destination IN ('On site','No access')) OR
            (v.status='On site' AND destination IN ('Completed','Follow-up needed','No access')))
        THEN RETURN 409; END IF;
    IF (waiting AND (review IS NULL OR NOT isfinite(review) OR review<=now())) OR
       (finished AND (waiting OR NOT signoff) AND btrim(why)='') OR
       (finished AND destination<>'No access' AND btrim(notes)='') THEN RETURN 400; END IF;
    SELECT * INTO STRICT t FROM tickets WHERE tenant_id=v.tenant_id AND id=v.ticket_id FOR UPDATE;
    IF t.state NOT IN ('Scheduled','In progress') THEN RETURN 409; END IF;
    UPDATE visits SET status=destination,version=version+1 WHERE tenant_id=v.tenant_id AND id=v.id;
    INSERT INTO field_steps(tenant_id,id,visit_id,actor,status,summary,minutes,parts,signed,reason)
        VALUES(v.tenant_id,gen_random_uuid(),v.id,v.technician_id,destination,notes,labour,used,signoff,why);
    UPDATE tickets SET version=version+1,
        state=CASE WHEN waiting THEN 'Waiting' WHEN destination='En route' THEN 'Scheduled' ELSE 'In progress' END,
        owner=coalesce(owner,v.technician_id),review_at=CASE WHEN waiting THEN review END,
        proposed=destination='Completed' AND NOT EXISTS(SELECT FROM visits j WHERE j.ticket_id=t.id AND
            j.tenant_id=t.tenant_id AND j.status IN ('Booked','En route','On site'))
        WHERE tenant_id=v.tenant_id AND id=v.ticket_id RETURNING * INTO t;
    kind:=CASE WHEN t.proposed THEN 'Resolution proposed' ELSE destination END;
    INSERT INTO ticket_entries(tenant_id,id,ticket_id,actor,kind,body,recorded,position)
        VALUES(t.tenant_id,gen_random_uuid(),t.id,v.technician_id,kind,
            CASE WHEN finished THEN concat_ws(' · ',nullif(notes,''),labour||' min',nullif(used,''),
                CASE WHEN signoff THEN 'Signed' ELSE 'Unsigned' END,nullif(why,''),t.review_at::text)
                ELSE destination END,clock_timestamp(),t.version);
    PERFORM record_event(v.technician_id,kind,jsonb_build_object('id',v.id,'version',v.version+1));
    RETURN 200;
END $$;
REVOKE ALL ON FUNCTION field_change(uuid,bigint,text,text,integer,text,boolean,text,timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION field_change(uuid,bigint,text,text,integer,text,boolean,text,timestamptz) TO sg_runtime;

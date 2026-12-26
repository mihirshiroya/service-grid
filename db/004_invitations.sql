CREATE TABLE IF NOT EXISTS invitations (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL DEFAULT gen_random_uuid(),
    request_id uuid NOT NULL,
    issuer text NOT NULL,
    subject text NOT NULL,
    role text NOT NULL CHECK (role IN ('Administrator','Manager','Technician','Accountant')),
    invited_by uuid NOT NULL,
    expires_at timestamptz NOT NULL DEFAULT now()+interval '48 hours',
    used_at timestamptz,
    PRIMARY KEY(tenant_id,id),
    UNIQUE(tenant_id,invited_by,request_id),
    FOREIGN KEY(tenant_id,invited_by) REFERENCES memberships(tenant_id,id)
);
ALTER TABLE invitations ENABLE ROW LEVEL SECURITY;
ALTER TABLE invitations FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS manage ON invitations;
CREATE POLICY manage ON invitations TO sg_migrate USING (
    tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid
);

CREATE OR REPLACE FUNCTION admin_actor() RETURNS uuid LANGUAGE plpgsql
SET search_path=pg_catalog,public AS $$
DECLARE actor uuid;
BEGIN
    SELECT m.id INTO actor FROM memberships m JOIN identities i ON i.id=m.identity_id
    WHERE m.active AND m.role='Administrator' AND i.issuer=current_setting('app.issuer')
        AND i.subject=current_setting('app.subject');
    IF actor IS NULL THEN RAISE EXCEPTION 'Denied' USING ERRCODE='SG403'; END IF;
    RETURN actor;
END $$;
REVOKE ALL ON FUNCTION admin_actor() FROM PUBLIC;

CREATE OR REPLACE FUNCTION record_event(actor uuid, kind text, payload jsonb) RETURNS void
LANGUAGE plpgsql SET search_path=pg_catalog,public AS $$
DECLARE
    tenant uuid := current_setting('app.tenant_id')::uuid;
    event uuid := gen_random_uuid();
BEGIN
    INSERT INTO company_events(tenant_id,id,actor_id,action,details)
        VALUES(tenant,event,actor,kind,payload);
    INSERT INTO company_outbox(tenant_id,id) VALUES(tenant,event);
END $$;
REVOKE ALL ON FUNCTION record_event(uuid,text,jsonb) FROM PUBLIC;

CREATE OR REPLACE FUNCTION invite_employee(request uuid, recipient text, assigned text)
RETURNS uuid LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE
    actor uuid;
    existing invitations%ROWTYPE;
    token uuid;
BEGIN
    PERFORM 1 FROM companies FOR UPDATE;
    actor := admin_actor();
    SELECT * INTO existing FROM invitations WHERE invited_by=actor AND request_id=request;
    IF FOUND THEN
        IF existing.subject<>recipient OR existing.role<>assigned THEN
            RAISE EXCEPTION 'Mismatch' USING ERRCODE='SG409';
        END IF;
        RETURN existing.id;
    END IF;
    INSERT INTO invitations(tenant_id,request_id,issuer,subject,role,invited_by)
        VALUES(current_setting('app.tenant_id')::uuid,request,current_setting('app.issuer'),recipient,assigned,actor)
        RETURNING id INTO token;
    PERFORM record_event(actor,'invitation.created',jsonb_build_object('role',assigned));
    RETURN token;
END $$;

CREATE OR REPLACE FUNCTION accept_invite(token uuid) RETURNS uuid
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE
    invitation invitations%ROWTYPE;
    person uuid;
    member uuid := gen_random_uuid();
BEGIN
    PERFORM 1 FROM companies FOR UPDATE;
    UPDATE invitations SET used_at=clock_timestamp()
        WHERE id=token AND issuer=current_setting('app.issuer') AND subject=current_setting('app.subject')
        AND used_at IS NULL AND expires_at>clock_timestamp() RETURNING * INTO invitation;
    IF NOT FOUND THEN RAISE EXCEPTION 'Unavailable' USING ERRCODE='SG404'; END IF;
    INSERT INTO identities(id,issuer,subject) VALUES(gen_random_uuid(),invitation.issuer,invitation.subject)
        ON CONFLICT(issuer,subject) DO UPDATE SET subject=excluded.subject RETURNING id INTO person;
    INSERT INTO memberships(tenant_id,id,identity_id,role,active)
        VALUES(invitation.tenant_id,member,person,invitation.role,true);
    PERFORM record_event(member,'invitation.accepted',jsonb_build_object('role',invitation.role));
    RETURN member;
END $$;
REVOKE ALL ON FUNCTION invite_employee(uuid,text,text), accept_invite(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION invite_employee(uuid,text,text), accept_invite(uuid) TO sg_runtime;

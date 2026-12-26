ALTER TABLE companies ADD COLUMN IF NOT EXISTS created_by uuid REFERENCES identities(id);
ALTER TABLE companies ADD COLUMN IF NOT EXISTS request_id uuid;
CREATE UNIQUE INDEX IF NOT EXISTS company_request ON companies(created_by,request_id);
CREATE TABLE IF NOT EXISTS company_settings (
    tenant_id uuid PRIMARY KEY REFERENCES companies(tenant_id),
    legal_name text NOT NULL,
    timezone text NOT NULL DEFAULT 'Asia/Kolkata',
    hours jsonb NOT NULL DEFAULT '{}',
    holidays date[] NOT NULL DEFAULT '{}',
    accent text NOT NULL DEFAULT '#006c60',
    support text,
    logo_id uuid,
    version bigint NOT NULL DEFAULT 1
);
CREATE TABLE IF NOT EXISTS company_events (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL DEFAULT gen_random_uuid(),
    actor_id uuid NOT NULL,
    action text NOT NULL,
    occurred_at timestamptz NOT NULL DEFAULT now(),
    details jsonb NOT NULL,
    PRIMARY KEY (tenant_id,id),
    FOREIGN KEY (tenant_id,actor_id) REFERENCES memberships(tenant_id,id)
);
CREATE TABLE IF NOT EXISTS company_outbox (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    processed_at timestamptz,
    PRIMARY KEY (tenant_id,id),
    FOREIGN KEY (tenant_id,id) REFERENCES company_events(tenant_id,id)
);
ALTER TABLE company_settings ENABLE ROW LEVEL SECURITY;
ALTER TABLE company_settings FORCE ROW LEVEL SECURITY;
ALTER TABLE company_events ENABLE ROW LEVEL SECURITY;
ALTER TABLE company_events FORCE ROW LEVEL SECURITY;
ALTER TABLE company_outbox ENABLE ROW LEVEL SECURITY;
ALTER TABLE company_outbox FORCE ROW LEVEL SECURITY;

-- Only the non-login application path through the functions below uses these
-- owner policies. Runtime has no direct write access to these tables.
DROP POLICY IF EXISTS provision ON identities;
CREATE POLICY provision ON identities TO sg_migrate USING (
    issuer=current_setting('app.issuer',true) AND subject=current_setting('app.subject',true)
);
DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['companies','memberships','company_settings','company_events','company_outbox'] LOOP
        EXECUTE format('DROP POLICY IF EXISTS manage ON %I',t);
        EXECUTE format('CREATE POLICY manage ON %I TO sg_migrate USING
            (tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid)',t);
    END LOOP;
END $$;

CREATE OR REPLACE FUNCTION create_company(request uuid, display_name text, legal text)
RETURNS uuid LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE
    actor uuid;
    member uuid := gen_random_uuid();
    event uuid := gen_random_uuid();
    tenant uuid;
BEGIN
    INSERT INTO identities(id,issuer,subject)
    VALUES(gen_random_uuid(),nullif(current_setting('app.issuer',true),''),
        nullif(current_setting('app.subject',true),''))
    ON CONFLICT(issuer,subject) DO UPDATE SET subject=excluded.subject RETURNING id INTO actor;
    -- Stable tenant key for the same verified identity and request.
    tenant := md5(actor::text || ':' || request::text)::uuid;
    PERFORM set_config('app.tenant_id',tenant::text,true);
    IF EXISTS(SELECT FROM companies WHERE created_by=actor AND request_id=request) THEN
        IF NOT EXISTS(SELECT FROM companies c JOIN company_settings s USING(tenant_id)
                      WHERE c.name=display_name AND s.legal_name=legal) THEN
            RAISE EXCEPTION 'Request mismatch' USING ERRCODE='SG409';
        END IF;
        RETURN tenant;
    END IF;
    INSERT INTO companies(tenant_id,name,created_by,request_id) VALUES(tenant,display_name,actor,request);
    INSERT INTO memberships VALUES(tenant,member,actor,'Administrator',true);
    INSERT INTO company_settings(tenant_id,legal_name) VALUES(tenant,legal);
    INSERT INTO company_events(tenant_id,id,actor_id,action,details)
        VALUES(tenant,event,member,'company.created','{}');
    INSERT INTO company_outbox(tenant_id,id) VALUES(tenant,event);
    RETURN tenant;
END $$;
REVOKE ALL ON FUNCTION create_company(uuid,text,text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION create_company(uuid,text,text) TO sg_runtime;

CREATE TABLE IF NOT EXISTS customers (
    tenant_id uuid NOT NULL REFERENCES companies(tenant_id),
    id uuid NOT NULL,
    name text NOT NULL,
    contact text NOT NULL,
    phone text NOT NULL,
    email text NOT NULL,
    preference text NOT NULL,
    billing text NOT NULL,
    archived boolean NOT NULL DEFAULT false,
    version bigint NOT NULL DEFAULT 1,
    PRIMARY KEY(tenant_id,id),
    CHECK (phone<>'' OR email<>'')
);
CREATE TABLE IF NOT EXISTS sites (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    customer_id uuid NOT NULL,
    name text NOT NULL,
    address text NOT NULL,
    version bigint NOT NULL DEFAULT 1,
    PRIMARY KEY(tenant_id,id),
    UNIQUE(tenant_id,customer_id,id),
    FOREIGN KEY(tenant_id,customer_id) REFERENCES customers(tenant_id,id)
);
CREATE TABLE IF NOT EXISTS desk_requests (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    actor uuid NOT NULL,
    fingerprint text NOT NULL,
    result_id uuid NOT NULL,
    PRIMARY KEY(tenant_id,id),
    FOREIGN KEY(tenant_id,actor) REFERENCES memberships(tenant_id,id)
);
CREATE OR REPLACE FUNCTION desk_allowed(company uuid) RETURNS boolean
LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog,public AS $$
    SELECT company=nullif(current_setting('app.tenant_id',true),'')::uuid
      AND EXISTS(SELECT FROM memberships WHERE tenant_id=company AND active AND role IN ('Administrator','Manager'))
$$;
DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['customers','sites','desk_requests'] LOOP
        EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY',t);
        EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY',t);
        EXECUTE format('DROP POLICY IF EXISTS desk ON %I',t);
        EXECUTE format('CREATE POLICY desk ON %I TO sg_runtime USING (desk_allowed(tenant_id)) WITH CHECK (desk_allowed(tenant_id))',t);
        EXECUTE format('GRANT SELECT, INSERT ON %I TO sg_runtime',t);
    END LOOP;
END $$;
GRANT UPDATE (archived, version) ON customers TO sg_runtime;
GRANT UPDATE (name,address,version) ON sites TO sg_runtime;

CREATE OR REPLACE FUNCTION desk_event(kind text, entity uuid) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE actor uuid;
BEGIN
    SELECT m.id INTO actor FROM memberships m JOIN identities i ON m.identity_id=i.id
    WHERE m.active AND m.role IN ('Manager','Administrator');
    IF actor IS NULL THEN RAISE insufficient_privilege; END IF;
    PERFORM record_event(actor,kind,jsonb_build_object('id',entity));
END $$;
REVOKE ALL ON FUNCTION desk_event(text,uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION desk_event(text,uuid) TO sg_runtime;

CREATE TABLE IF NOT EXISTS tickets (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    customer_id uuid NOT NULL,
    site_id uuid NOT NULL,
    address text NOT NULL,
    reference text NOT NULL,
    channel text NOT NULL,
    issue text NOT NULL,
    category text NOT NULL,
    priority text NOT NULL,
    skills text NOT NULL,
    duration integer NOT NULL CHECK(duration>0),
    owner uuid,
    state text NOT NULL CHECK(state IN ('New','Triaged','Canceled')),
    opened timestamptz NOT NULL,
    response_due timestamptz NOT NULL,
    resolution_due timestamptz NOT NULL,
    warn_at timestamptz NOT NULL, resolution_warn timestamptz NOT NULL,
    responded timestamptz,
    policy text NOT NULL,
    version bigint NOT NULL,
    PRIMARY KEY(tenant_id,id),
    UNIQUE(tenant_id,reference),
    FOREIGN KEY(tenant_id,customer_id,site_id) REFERENCES sites(tenant_id,customer_id,id),
    FOREIGN KEY(tenant_id,owner) REFERENCES memberships(tenant_id,id)
);
CREATE TABLE IF NOT EXISTS ticket_entries (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    ticket_id uuid NOT NULL,
    actor uuid NOT NULL,
    kind text NOT NULL,
    body text NOT NULL,
    recorded timestamptz NOT NULL,
    position bigint NOT NULL,
    PRIMARY KEY(tenant_id,id),
    UNIQUE(tenant_id,ticket_id,position),
    FOREIGN KEY(tenant_id,ticket_id) REFERENCES tickets(tenant_id,id),
    FOREIGN KEY(tenant_id,actor) REFERENCES memberships(tenant_id,id)
);
DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['tickets','ticket_entries'] LOOP
        EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY',t);
        EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY',t);
        EXECUTE format('DROP POLICY IF EXISTS desk ON %I',t);
        EXECUTE format('CREATE POLICY desk ON %I TO sg_runtime USING (desk_allowed(tenant_id)) WITH CHECK (desk_allowed(tenant_id))',t);
        EXECUTE format('GRANT SELECT,INSERT ON %I TO sg_runtime',t);
    END LOOP;
END $$;
GRANT UPDATE(state,skills,version,responded) ON tickets TO sg_runtime;
CREATE INDEX IF NOT EXISTS ticket_customer ON tickets(tenant_id,customer_id);
CREATE OR REPLACE FUNCTION desk_calendar() RETURNS text
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
BEGIN
    IF NOT EXISTS(SELECT FROM memberships m JOIN identities i ON i.id=m.identity_id
        WHERE m.active AND m.role IN ('Manager','Administrator')) THEN RAISE insufficient_privilege; END IF;
    RETURN (SELECT jsonb_build_object('Timezone',timezone,'Hours',hours,'Holidays',holidays)::text FROM company_settings);
END $$;
REVOKE ALL ON FUNCTION desk_calendar() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION desk_calendar() TO sg_runtime;

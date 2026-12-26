CREATE TABLE IF NOT EXISTS workforce_profiles (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    schedule text NOT NULL,
    version bigint NOT NULL,
    PRIMARY KEY (tenant_id,id),
    FOREIGN KEY (tenant_id,id) REFERENCES memberships(tenant_id,id)
);
CREATE TABLE IF NOT EXISTS approved_leave (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    employee uuid NOT NULL,
    starts timestamptz NOT NULL,
    ends timestamptz NOT NULL,
    approver uuid NOT NULL,
    CHECK (starts<ends),
    PRIMARY KEY (tenant_id,id),
    FOREIGN KEY (tenant_id,employee) REFERENCES workforce_profiles(tenant_id,id),
    FOREIGN KEY (tenant_id,approver) REFERENCES memberships(tenant_id,id)
);
DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['workforce_profiles','approved_leave'] LOOP
        EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY',t);
        EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY',t);
        EXECUTE format('DROP POLICY IF EXISTS desk ON %I',t);
        EXECUTE format('CREATE POLICY desk ON %I TO sg_runtime USING (desk_allowed(tenant_id)) WITH CHECK (desk_allowed(tenant_id))',t);
        EXECUTE format('GRANT SELECT, INSERT ON %I TO sg_runtime',t);
    END LOOP;
END $$;
GRANT UPDATE (schedule, version) ON workforce_profiles TO sg_runtime;
CREATE OR REPLACE FUNCTION active_technicians() RETURNS SETOF uuid
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
BEGIN
    IF NOT EXISTS (SELECT FROM memberships m JOIN identities i ON i.id=m.identity_id
        WHERE m.active AND m.role IN ('Administrator','Manager')) THEN RAISE insufficient_privilege; END IF;
    RETURN QUERY SELECT m.id FROM memberships m WHERE m.active AND m.role='Technician' ORDER BY m.id;
END $$;
REVOKE ALL ON FUNCTION active_technicians() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION active_technicians() TO sg_runtime;

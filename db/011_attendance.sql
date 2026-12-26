CREATE TABLE IF NOT EXISTS attendance (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    employee uuid NOT NULL,
    shift_start timestamptz NOT NULL,
    shift_end timestamptz NOT NULL,
    punched_in timestamptz NOT NULL,
    punched_out timestamptz,
    version bigint NOT NULL,
    PRIMARY KEY(tenant_id,id),
    FOREIGN KEY(tenant_id,employee) REFERENCES workforce_profiles(tenant_id,id),
    UNIQUE(tenant_id,employee,shift_start),
    CHECK (shift_end>shift_start AND punched_out>=punched_in)
);
CREATE UNIQUE INDEX IF NOT EXISTS one_open_session ON attendance(tenant_id,employee) WHERE punched_out IS NULL;
ALTER TABLE attendance ENABLE ROW LEVEL SECURITY;
ALTER TABLE attendance FORCE ROW LEVEL SECURITY;
CREATE OR REPLACE FUNCTION own_shift(company uuid, employee uuid) RETURNS boolean
LANGUAGE sql STABLE SECURITY INVOKER SET search_path=pg_catalog,public AS $$
    SELECT company=nullif(current_setting('app.tenant_id',true),'')::uuid
        AND EXISTS(SELECT FROM memberships m WHERE m.tenant_id=company AND m.id=employee AND m.active AND m.role='Technician')
$$;
DROP POLICY IF EXISTS punch ON attendance;
CREATE POLICY punch ON attendance TO sg_runtime USING (desk_allowed(tenant_id) OR own_shift(tenant_id,employee));
GRANT SELECT,INSERT,UPDATE(punched_in,punched_out,version) ON attendance TO sg_runtime;
DROP POLICY IF EXISTS self_schedule ON workforce_profiles;
CREATE POLICY self_schedule ON workforce_profiles FOR SELECT TO sg_runtime USING (own_shift(tenant_id,id));
DROP POLICY IF EXISTS self_leave ON approved_leave;
CREATE POLICY self_leave ON approved_leave FOR SELECT TO sg_runtime USING (own_shift(tenant_id,employee));
DROP POLICY IF EXISTS punch_request ON desk_requests;
CREATE POLICY punch_request ON desk_requests TO sg_runtime USING (own_shift(tenant_id,actor));
CREATE OR REPLACE FUNCTION punch_event(entity uuid) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE actor uuid;
BEGIN
    SELECT m.id INTO actor FROM memberships m JOIN identities i ON i.id=m.identity_id
    WHERE m.active AND m.role='Technician';
    IF actor IS NULL THEN RAISE insufficient_privilege; END IF;
    PERFORM record_event(actor,'AttendancePunch',jsonb_build_object('id',entity));
END $$;
CREATE OR REPLACE FUNCTION attendance_calendar() RETURNS text
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
BEGIN
    IF NOT EXISTS (SELECT FROM memberships m JOIN identities i ON i.id=m.identity_id
        WHERE m.active AND m.role IN ('Administrator','Manager','Technician')) THEN RAISE insufficient_privilege; END IF;
    RETURN (SELECT jsonb_build_object('Timezone',timezone,'Hours',hours,'Holidays',holidays)::text FROM company_settings);
END $$;
REVOKE ALL ON FUNCTION punch_event(uuid),attendance_calendar() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION punch_event(uuid),attendance_calendar() TO sg_runtime;

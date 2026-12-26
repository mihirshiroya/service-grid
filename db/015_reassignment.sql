-- Trigger owner remains subject to tenant isolation, including on revocation.
DROP POLICY IF EXISTS manage ON workforce_profiles;
CREATE POLICY manage ON workforce_profiles TO sg_migrate USING (
    tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
DROP POLICY IF EXISTS manage ON visits;
CREATE POLICY manage ON visits TO sg_migrate USING (
    tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);

CREATE OR REPLACE FUNCTION flag_affected_visits() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE
    employee_id uuid;
    reason text;
    affected tstzrange;
BEGIN
    IF TG_TABLE_NAME='memberships' THEN
        IF NOT OLD.active OR OLD.role<>'Technician' OR (NEW.active AND NEW.role='Technician') THEN RETURN NEW; END IF;
        employee_id:=NEW.id;
        reason:='Technician access revoked';
        affected:=tstzrange(NULL,NULL,'[)');
    ELSE
        employee_id:=NEW.employee;
        reason:='Approved leave';
        affected:=tstzrange(NEW.starts,NEW.ends,'[)');
    END IF;
    PERFORM 1 FROM workforce_profiles WHERE tenant_id=NEW.tenant_id AND id=employee_id FOR UPDATE;
    UPDATE visits SET reassign_reason=reason,version=version+1
        WHERE tenant_id=NEW.tenant_id AND technician_id=employee_id AND status='Booked'
          AND tstzrange(starts_at,ends_at,'[)') && affected;
    RETURN NEW;
END $$;
REVOKE ALL ON FUNCTION flag_affected_visits() FROM PUBLIC;
DROP TRIGGER IF EXISTS leave_dispatch ON approved_leave;
CREATE TRIGGER leave_dispatch AFTER INSERT ON approved_leave
    FOR EACH ROW EXECUTE FUNCTION flag_affected_visits();
DROP TRIGGER IF EXISTS access_dispatch ON memberships;
CREATE TRIGGER access_dispatch AFTER UPDATE OF active,role ON memberships
    FOR EACH ROW EXECUTE FUNCTION flag_affected_visits();

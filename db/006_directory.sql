CREATE OR REPLACE FUNCTION my_companies()
RETURNS TABLE(company_id uuid,display_name text,member_role text)
LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,public AS $$
DECLARE
    entry record;
BEGIN
    PERFORM set_config('app.lookup','on',true);
    FOR entry IN SELECT tenant_id,role FROM memberships LOOP
        PERFORM set_config('app.tenant_id',entry.tenant_id::text,true);
        RETURN QUERY SELECT c.tenant_id,c.name,entry.role FROM companies c WHERE c.tenant_id=entry.tenant_id;
    END LOOP;
    PERFORM set_config('app.lookup','off',true);
    PERFORM set_config('app.tenant_id','',true);
END $$;
REVOKE ALL ON FUNCTION my_companies() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION my_companies() TO sg_runtime;

CREATE OR REPLACE FUNCTION staff_history()
RETURNS TABLE(event_id uuid, changed_by uuid, recorded_at timestamptz, change jsonb)
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
BEGIN
    PERFORM admin_actor();
    RETURN QUERY SELECT e.id,e.actor_id,e.occurred_at,e.details FROM company_events e
        WHERE e.action='employee.changed' ORDER BY e.occurred_at DESC LIMIT 100;
END $$;
REVOKE ALL ON FUNCTION staff_history() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION staff_history() TO sg_runtime;

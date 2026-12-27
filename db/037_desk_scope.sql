-- One round trip for transaction-local scope, write serialization and role lookup.
-- SECURITY INVOKER preserves the runtime identity and membership policies.
CREATE FUNCTION begin_desk(company uuid,issuer_name text,subject_name text,writing boolean,access_kind text)
RETURNS uuid LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,public AS $$
DECLARE actor uuid;
BEGIN
 PERFORM set_config('app.issuer',issuer_name,true),set_config('app.subject',subject_name,true),
         set_config('app.tenant_id',company::text,true),set_config('app.lookup','off',true);
 IF writing THEN PERFORM pg_advisory_xact_lock(hashtextextended(company::text,0)); END IF;
 SELECT id INTO actor FROM memberships WHERE tenant_id=company AND active AND
   CASE access_kind WHEN 'finance' THEN role IN ('Administrator','Accountant')
                    WHEN 'personal' THEN role='Technician'
                    WHEN 'desk' THEN role IN ('Administrator','Manager')
                    ELSE false END;
 RETURN coalesce(actor,'00000000-0000-0000-0000-000000000000'::uuid);
END $$;
REVOKE ALL ON FUNCTION begin_desk(uuid,text,text,boolean,text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION begin_desk(uuid,text,text,boolean,text) TO sg_runtime;

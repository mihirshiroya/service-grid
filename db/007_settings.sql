ALTER TABLE company_settings ADD COLUMN IF NOT EXISTS logo_png bytea;
CREATE OR REPLACE FUNCTION read_settings() RETURNS text
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
BEGIN
    PERFORM admin_actor();
    RETURN (SELECT jsonb_build_object('displayName',c.name,'legalName',s.legal_name,
        'timezone',s.timezone,'hours',s.hours,'holidays',s.holidays,'accent',s.accent,
        'support',coalesce(s.support,''),'logo',replace(encode(s.logo_png,'base64'),chr(10),''),
        'version',s.version)::text
        FROM companies c JOIN company_settings s USING(tenant_id));
END $$;
CREATE OR REPLACE FUNCTION update_settings(data jsonb) RETURNS uuid
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE actor uuid;
BEGIN
    PERFORM 1 FROM companies FOR UPDATE;
    actor := admin_actor();
    UPDATE company_settings SET legal_name=data->>'legalName',timezone=data->>'timezone',
        hours=data->'hours',holidays=ARRAY(SELECT jsonb_array_elements_text(data->'holidays')::date),
        accent=data->>'accent',support=data->>'support',logo_png=decode(data->>'logo','base64'),
        version=version+1 WHERE version=(data->>'version')::bigint;
    IF NOT FOUND THEN RAISE EXCEPTION 'Stale' USING ERRCODE='SG412'; END IF;
    UPDATE companies SET name=data->>'displayName';
    PERFORM record_event(actor,'settings.changed',jsonb_build_object('previousVersion',data->'version'));
    RETURN current_setting('app.tenant_id')::uuid;
END $$;
REVOKE ALL ON FUNCTION read_settings(),update_settings(jsonb) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION read_settings(),update_settings(jsonb) TO sg_runtime;

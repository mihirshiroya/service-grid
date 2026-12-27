-- Let the planner evaluate membership once for a statement. Keep the
-- tenant comparison on each row, including every insert and update.
DO $$
DECLARE relation_name text;
BEGIN
 FOREACH relation_name IN ARRAY ARRAY['workforce_profiles','approved_leave','visits','ticket_entries','customers','sites'] LOOP
    EXECUTE format('ALTER POLICY desk ON %I USING
      (tenant_id=nullif(current_setting(''app.tenant_id'', true),'''')::uuid
       AND (SELECT public.desk_allowed(nullif(current_setting(''app.tenant_id'',true),'''')::uuid)))
      WITH CHECK (tenant_id=nullif(current_setting(''app.tenant_id'', true),'''')::uuid
       AND (SELECT public.desk_allowed(nullif(current_setting(''app.tenant_id'',true),'''')::uuid)))',relation_name);
 END LOOP;
END $$;
ALTER POLICY desk ON tickets WITH CHECK
 (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid
  AND (SELECT public.desk_allowed(nullif(current_setting('app.tenant_id',true),'')::uuid)));

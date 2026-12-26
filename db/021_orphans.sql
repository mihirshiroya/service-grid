DROP POLICY IF EXISTS recovery ON evidence;
CREATE POLICY recovery ON evidence FOR SELECT TO sg_migrate USING
    (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
CREATE OR REPLACE FUNCTION evidence_referenced(target uuid) RETURNS boolean
LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
    SELECT NOT EXISTS(SELECT FROM companies) OR EXISTS(SELECT FROM evidence WHERE id=target)
$$;
REVOKE ALL ON FUNCTION evidence_referenced(uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION evidence_referenced(uuid) TO sg_runtime;

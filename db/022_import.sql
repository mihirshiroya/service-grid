CREATE TABLE IF NOT EXISTS import_sources(
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    source text NOT NULL,
    customer_id uuid NOT NULL,
    site_id uuid NOT NULL,
    PRIMARY KEY(tenant_id,id),
    UNIQUE(tenant_id,source),
    FOREIGN KEY(tenant_id,customer_id,site_id) REFERENCES sites(tenant_id,customer_id,id)
);
ALTER TABLE import_sources ENABLE ROW LEVEL SECURITY;
ALTER TABLE import_sources FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS desk ON import_sources;
CREATE POLICY desk ON import_sources TO sg_runtime USING (desk_allowed(tenant_id));
GRANT SELECT,INSERT ON import_sources TO sg_runtime;

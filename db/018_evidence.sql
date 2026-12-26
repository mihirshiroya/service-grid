CREATE TABLE IF NOT EXISTS evidence (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    visit_id uuid NOT NULL,
    media text NOT NULL CHECK(media IN ('image/png','image/jpeg')),
    PRIMARY KEY(tenant_id,id),
    FOREIGN KEY(tenant_id,visit_id) REFERENCES visits(tenant_id,id)
);
ALTER TABLE evidence ENABLE ROW LEVEL SECURITY;
ALTER TABLE evidence FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS review ON evidence;
CREATE POLICY review ON evidence FOR SELECT TO sg_runtime USING (desk_allowed(tenant_id));
DROP POLICY IF EXISTS attach ON evidence;
CREATE POLICY attach ON evidence FOR INSERT TO sg_runtime WITH CHECK (
    EXISTS(SELECT FROM visits v WHERE (v.tenant_id,v.id)=(evidence.tenant_id,evidence.visit_id)
        AND own_shift(v.tenant_id,v.technician_id) AND v.status IN ('Completed','Follow-up needed','No access'))
);
GRANT INSERT,SELECT ON evidence TO sg_runtime;

CREATE TABLE IF NOT EXISTS previous_schedules (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    employee uuid NOT NULL,
    schedule text NOT NULL,
    effective_from timestamptz NOT NULL,
    effective_until timestamptz NOT NULL,
    PRIMARY KEY(tenant_id,id),
    FOREIGN KEY(tenant_id,employee) REFERENCES workforce_profiles(tenant_id,id)
);
ALTER TABLE previous_schedules ENABLE ROW LEVEL SECURITY;
ALTER TABLE previous_schedules FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS desk ON previous_schedules;
CREATE POLICY desk ON previous_schedules TO sg_runtime USING (desk_allowed(tenant_id));
GRANT SELECT, INSERT ON previous_schedules TO sg_runtime;

ALTER TABLE workforce_profiles ADD COLUMN IF NOT EXISTS effective_from timestamptz NOT NULL DEFAULT now();
CREATE TABLE IF NOT EXISTS attendance_edits (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    session_id uuid NOT NULL,
    actor uuid NOT NULL,
    at_utc timestamptz NOT NULL,
    reason text NOT NULL CHECK (length(trim(reason))>0),
    old_in timestamptz,
    old_out timestamptz,
    new_in timestamptz NOT NULL,
    new_out timestamptz NOT NULL,
    PRIMARY KEY(tenant_id,id),
    FOREIGN KEY(tenant_id,session_id) REFERENCES attendance(tenant_id,id),
    FOREIGN KEY(tenant_id,actor) REFERENCES memberships(tenant_id,id)
);
ALTER TABLE attendance_edits ENABLE ROW LEVEL SECURITY;
ALTER TABLE attendance_edits FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS desk ON attendance_edits;
CREATE POLICY desk ON attendance_edits TO sg_runtime USING (desk_allowed(tenant_id));
GRANT SELECT, INSERT ON attendance_edits TO sg_runtime;
GRANT UPDATE(effective_from) ON workforce_profiles TO sg_runtime;

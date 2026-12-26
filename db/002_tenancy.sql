CREATE TABLE IF NOT EXISTS identities (
    id uuid PRIMARY KEY,
    issuer text NOT NULL,
    subject text NOT NULL,
    UNIQUE (issuer, subject)
);
CREATE TABLE IF NOT EXISTS companies (
    tenant_id uuid PRIMARY KEY,
    name text NOT NULL
);
CREATE TABLE IF NOT EXISTS memberships (
    tenant_id uuid NOT NULL REFERENCES companies(tenant_id),
    id uuid NOT NULL,
    identity_id uuid NOT NULL REFERENCES identities(id),
    role text NOT NULL CHECK (role IN ('Administrator','Manager','Technician','Accountant')),
    active boolean NOT NULL DEFAULT true,
    PRIMARY KEY (tenant_id,id),
    UNIQUE (tenant_id,identity_id)
);

ALTER TABLE identities ENABLE ROW LEVEL SECURITY;
ALTER TABLE identities FORCE ROW LEVEL SECURITY;
ALTER TABLE companies ENABLE ROW LEVEL SECURITY;
ALTER TABLE companies FORCE ROW LEVEL SECURITY;
ALTER TABLE memberships ENABLE ROW LEVEL SECURITY;
ALTER TABLE memberships FORCE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS self ON identities;
CREATE POLICY self ON identities FOR SELECT TO sg_runtime USING (
    issuer = nullif(current_setting('app.issuer', true),'')
    AND subject = nullif(current_setting('app.subject', true),'')
);
DROP POLICY IF EXISTS own_memberships ON memberships;
CREATE POLICY own_memberships ON memberships FOR SELECT TO sg_runtime USING (
    active AND identity_id IN (SELECT id FROM identities)
    AND (current_setting('app.lookup', true) = 'on'
         OR tenant_id = nullif(current_setting('app.tenant_id', true),'')::uuid)
);
DROP POLICY IF EXISTS selected_company ON companies;
CREATE POLICY selected_company ON companies FOR SELECT TO sg_runtime USING (
    tenant_id = nullif(current_setting('app.tenant_id', true),'')::uuid
    AND tenant_id IN (SELECT tenant_id FROM memberships)
);
GRANT SELECT ON identities, companies, memberships TO sg_runtime;

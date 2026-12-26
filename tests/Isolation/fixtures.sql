-- Only executed on the disposable test database in a single setup transaction.
CREATE POLICY fixture ON identities FOR INSERT TO sg_migrate WITH CHECK (true);
CREATE POLICY fixture ON memberships FOR INSERT TO sg_migrate WITH CHECK (true);
CREATE POLICY fixture ON companies FOR INSERT TO sg_migrate WITH CHECK (true);
INSERT INTO identities VALUES
(md5('shared')::uuid,'https://example.invalid','shared'),
(md5('solo')::uuid,'https://example.invalid','solo');
INSERT INTO companies VALUES (md5('A')::uuid,'A'), (md5('B')::uuid,'B');
INSERT INTO memberships VALUES
(md5('A')::uuid,md5('shared')::uuid,md5('shared')::uuid,'Manager',true),
(md5('B')::uuid,md5('shared')::uuid,md5('shared')::uuid,'Technician',true),
(md5('A')::uuid,md5('solo')::uuid,md5('solo')::uuid,'Accountant',true),
(md5('B')::uuid,md5('solo')::uuid,md5('solo')::uuid,'Administrator',false);
DROP POLICY fixture ON identities;
DROP POLICY fixture ON companies;
DROP POLICY fixture ON memberships;

-- Test-only ticket shape. Business tables are introduced in Step 05.
CREATE TABLE ticket_samples (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    number text NOT NULL,
    owner_id uuid NOT NULL,
    PRIMARY KEY (tenant_id,id),
    UNIQUE (tenant_id,number),
    FOREIGN KEY (tenant_id,owner_id) REFERENCES memberships(tenant_id,id)
);
INSERT INTO ticket_samples VALUES
(md5('A')::uuid,md5('first')::uuid,'SG-1042',md5('shared')::uuid),
(md5('B')::uuid,md5('second')::uuid,'SG-1042',md5('shared')::uuid);
ALTER TABLE ticket_samples ENABLE ROW LEVEL SECURITY;
ALTER TABLE ticket_samples FORCE ROW LEVEL SECURITY;
CREATE POLICY visible_ticket ON ticket_samples FOR SELECT TO sg_runtime USING (
    tenant_id IN (SELECT tenant_id FROM companies)
);
GRANT SELECT ON ticket_samples TO sg_runtime;

-- An expired invitation in A, invisible to ordinary membership queries.
SELECT set_config('app.tenant_id',md5('A')::uuid::text,true);
INSERT INTO invitations(tenant_id,id,request_id,issuer,subject,role,invited_by,expires_at)
VALUES(md5('A')::uuid,'00000000-0000-0000-0000-000000000001',gen_random_uuid(),
'https://example.invalid','expired','Manager',md5('shared')::uuid,now()-interval '1 second');

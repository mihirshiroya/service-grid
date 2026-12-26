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

-- Synthetic past shifts for missing punch review, under the test setup role.
CREATE POLICY fixture ON workforce_profiles FOR INSERT TO sg_migrate WITH CHECK (true);
CREATE POLICY fixture ON attendance FOR INSERT TO sg_migrate WITH CHECK (true);
CREATE POLICY fixture ON memberships FOR INSERT TO sg_migrate WITH CHECK (true);
CREATE POLICY fixture ON identities FOR INSERT TO sg_migrate WITH CHECK (true);
INSERT INTO identities VALUES (md5('missed')::uuid,'https://example.invalid','missed');
INSERT INTO memberships(tenant_id,id,identity_id,role,active)
VALUES(md5('A')::uuid,md5('missed')::uuid,md5('missed')::uuid,'Technician',true);
INSERT INTO company_settings(tenant_id,legal_name,timezone) VALUES(md5('A')::uuid,'Test','UTC');
INSERT INTO workforce_profiles(tenant_id,id,schedule,version,effective_from)
VALUES(md5('A')::uuid,md5('missed')::uuid,
jsonb_build_object('Name','Example','Skills','[]'::jsonb,'Areas','[]'::jsonb,
'Shifts',jsonb_build_array(jsonb_build_object('Day',extract(dow from current_date-1)::int,
'Start','09:00:00','End','17:00:00','Breaks','[]'::jsonb)))::text,1,now()-interval '6 days');
INSERT INTO attendance VALUES(md5('A')::uuid,gen_random_uuid(),md5('missed')::uuid,
current_date-3+time '09:00',current_date-3+time '17:00',current_date-3+time '09:05',NULL,1);
DROP POLICY fixture ON identities;
DROP POLICY fixture ON memberships;
DROP POLICY fixture ON attendance;
DROP POLICY fixture ON workforce_profiles;

-- A synthetic expired lease for the process restart test.
SELECT set_config('app.tenant_id',md5('B')::uuid::text,true);
INSERT INTO company_events(tenant_id,id,actor_id,action,details)
    VALUES(md5('B')::uuid,md5('restart')::uuid,md5('shared')::uuid,'restart-test','{}');
INSERT INTO company_outbox(tenant_id,id,lease,available_at,attempts)
    VALUES(md5('B')::uuid,md5('restart')::uuid,gen_random_uuid(),now()-interval '1 minute',1);
CREATE FUNCTION fixture_status() RETURNS TABLE(attempts int,done boolean)
LANGUAGE sql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
    SELECT attempts,processed_at IS NOT NULL FROM company_outbox WHERE id=md5('restart')::uuid
$$;
REVOKE ALL ON FUNCTION fixture_status() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION fixture_status() TO sg_runtime;

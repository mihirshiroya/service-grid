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

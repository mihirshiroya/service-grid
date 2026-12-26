ALTER TABLE visits ADD COLUMN IF NOT EXISTS parts text NOT NULL DEFAULT '';
ALTER TABLE visits ADD COLUMN IF NOT EXISTS instructions text NOT NULL DEFAULT '';
GRANT UPDATE(parts,instructions) ON visits TO sg_runtime;

-- Permit only the scoped definer to join the two desk tables for assigned jobs.
DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['visits','tickets','customers'] LOOP
        EXECUTE format('DROP POLICY IF EXISTS field_lookup ON %I', t);
        EXECUTE format('CREATE POLICY field_lookup ON %I FOR SELECT TO sg_migrate USING
            (tenant_id=nullif(current_setting(''app.tenant_id'',true),'''')::uuid)', t);
    END LOOP;
END $$;
CREATE OR REPLACE FUNCTION field_contacts() RETURNS TABLE(visit_id uuid, contact text, phone text, email text, issue text)
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
    SELECT v.id,c.contact,c.phone,c.email,t.issue FROM visits v
    JOIN memberships m ON (m.tenant_id,m.id)=(v.tenant_id,v.technician_id)
    JOIN identities i ON i.id=m.identity_id
    JOIN tickets t ON (t.tenant_id,t.id)=(v.tenant_id,v.ticket_id)
    JOIN customers c ON (c.tenant_id,c.id)=(t.tenant_id,t.customer_id)
    WHERE m.active AND m.role='Technician' AND v.reassign_reason IS NULL
      AND v.status IN ('Booked','En route','On site')
$$;
REVOKE ALL ON FUNCTION field_contacts() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION field_contacts() TO sg_runtime;

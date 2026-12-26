ALTER TABLE tickets ADD COLUMN IF NOT EXISTS resumed boolean NOT NULL DEFAULT false;
GRANT UPDATE(resumed) ON tickets TO sg_runtime;
ALTER TABLE tickets ADD COLUMN IF NOT EXISTS repeat_of uuid;
ALTER TABLE tickets ADD CONSTRAINT parent_ticket FOREIGN KEY (tenant_id,repeat_of) REFERENCES tickets(tenant_id,id);
ALTER TABLE desk_requests ADD COLUMN IF NOT EXISTS transition text;

CREATE OR REPLACE FUNCTION my_followups() RETURNS TABLE(ticket_id uuid,reference text,version bigint,review_at timestamptz)
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
    SELECT t.id,t.reference,t.version,t.review_at
    FROM tickets t JOIN LATERAL (
        SELECT v.technician_id FROM visits v JOIN field_steps s ON (v.tenant_id,v.id)=(s.tenant_id,s.visit_id)
        WHERE v.ticket_id=t.id AND s.status IN ('No access','Follow-up needed') ORDER BY s.recorded DESC LIMIT 1
    ) lead ON true
    JOIN memberships m ON m.id=lead.technician_id AND m.tenant_id=t.tenant_id
    JOIN identities i ON i.id=m.identity_id
    WHERE t.state='Waiting' AND m.role='Technician' AND m.active
$$;
CREATE OR REPLACE FUNCTION resume_followup(target uuid,expected bigint,note text) RETURNS integer
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE actor uuid; company uuid; revision bigint;
BEGIN
    SELECT m.id,m.tenant_id INTO actor,company FROM memberships m JOIN identities i ON i.id=m.identity_id
        WHERE m.role='Technician' AND m.active;
    IF actor IS NULL OR NOT EXISTS(SELECT FROM my_followups() WHERE ticket_id=target) THEN RETURN 404; END IF;
    IF btrim(note)='' OR length(note)>4000 THEN RETURN 400; END IF;
    UPDATE tickets SET state='In progress',resumed=true,review_at=NULL,version=version+1 WHERE id=target
        AND version=expected AND state='Waiting' RETURNING version INTO revision;
    IF NOT FOUND THEN RETURN 412; END IF;
    INSERT INTO ticket_entries VALUES(company,gen_random_uuid(),target,actor,'Resume',note,now(),revision);
    PERFORM record_event(actor,'Resume',jsonb_build_object('id',target));
    RETURN 200;
END $$;
REVOKE ALL ON FUNCTION my_followups(),resume_followup(uuid,bigint,text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION my_followups(),resume_followup(uuid,bigint,text) TO sg_runtime;

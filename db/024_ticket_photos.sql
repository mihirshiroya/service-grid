CREATE TABLE IF NOT EXISTS upload_grants (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    ticket_id uuid NOT NULL,
    actor uuid NOT NULL,
    expires timestamptz NOT NULL,
    used boolean NOT NULL DEFAULT false,
    PRIMARY KEY(tenant_id,id),
    UNIQUE(tenant_id,ticket_id,id),
    FOREIGN KEY(tenant_id,ticket_id) REFERENCES tickets(tenant_id,id),
    FOREIGN KEY(tenant_id,actor) REFERENCES memberships(tenant_id,id)
);
ALTER TABLE upload_grants ENABLE ROW LEVEL SECURITY;
ALTER TABLE upload_grants FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS personal ON upload_grants;
CREATE POLICY personal ON upload_grants TO sg_runtime USING
    (desk_allowed(tenant_id) AND actor IN (SELECT id FROM memberships WHERE active));
GRANT INSERT,SELECT,UPDATE(used) ON upload_grants TO sg_runtime;

ALTER TABLE evidence ALTER COLUMN visit_id DROP NOT NULL;
ALTER TABLE evidence ADD COLUMN IF NOT EXISTS ticket_id uuid;
ALTER TABLE evidence ADD COLUMN IF NOT EXISTS grant_id uuid;
ALTER TABLE evidence ADD CONSTRAINT evidence_parent CHECK
    ((visit_id IS NOT NULL AND ticket_id IS NULL AND grant_id IS NULL) OR
     (visit_id IS NULL AND ticket_id IS NOT NULL AND grant_id IS NOT NULL));
ALTER TABLE evidence ADD FOREIGN KEY (tenant_id,ticket_id,grant_id)
    REFERENCES upload_grants(tenant_id,ticket_id,id);
CREATE POLICY intake ON evidence FOR INSERT TO sg_runtime WITH CHECK (
    desk_allowed(tenant_id) AND EXISTS(SELECT FROM upload_grants g
        WHERE (g.tenant_id,g.ticket_id,g.id)=(evidence.tenant_id,evidence.ticket_id,evidence.grant_id)
          AND NOT g.used AND g.expires>now())
);

-- Authorize the selected company once per statement, then compare each row's key.
ALTER POLICY desk ON tickets TO sg_runtime
 USING (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid
        AND (SELECT desk_allowed(nullif(current_setting('app.tenant_id',true),'')::uuid)))
 WITH CHECK (desk_allowed(tenant_id));
CREATE INDEX ticket_history_priority ON tickets(tenant_id,
 (CASE WHEN responded IS NULL THEN response_due ELSE resolution_due END),id);

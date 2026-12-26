CREATE INDEX ticket_queue_priority ON tickets(tenant_id,
 (CASE WHEN responded IS NULL THEN response_due ELSE resolution_due END),id)
 WHERE state NOT IN ('Canceled','Closed');

-- System probes only. No company data.
CREATE TABLE IF NOT EXISTS system_outbox (
    id uuid PRIMARY KEY,
    kind text NOT NULL CHECK (kind = 'probe'),
    created_at timestamptz NOT NULL DEFAULT now(),
    processed_at timestamptz
);
CREATE TABLE IF NOT EXISTS probe_receipts (
    event_id uuid PRIMARY KEY REFERENCES system_outbox(id),
    received_at timestamptz NOT NULL DEFAULT now()
);
GRANT SELECT, INSERT (id, kind), UPDATE (processed_at) ON system_outbox TO sg_runtime;
GRANT SELECT, INSERT (event_id) ON probe_receipts TO sg_runtime;

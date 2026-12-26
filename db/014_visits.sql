ALTER TABLE tickets DROP CONSTRAINT IF EXISTS tickets_state_check;
ALTER TABLE tickets ADD CONSTRAINT tickets_state_check CHECK (state IN ('New','Triaged','Scheduled','Waiting','Canceled'));

CREATE TABLE IF NOT EXISTS visits (
    tenant_id uuid NOT NULL,
    id uuid NOT NULL,
    ticket_id uuid NOT NULL,
    technician_id uuid NOT NULL,
    starts_at timestamptz NOT NULL,
    ends_at timestamptz NOT NULL,
    buffer_minutes integer NOT NULL CHECK (buffer_minutes BETWEEN 0 AND 240),
    buffered tstzrange NOT NULL,
    area text NOT NULL,
    address text NOT NULL,
    status text NOT NULL CHECK (status IN ('Booked','En route','On site','Completed','Follow-up needed','Canceled','No access')),
    version bigint NOT NULL CHECK (version>0),
    reassign_reason text,
    PRIMARY KEY (tenant_id,id),
    FOREIGN KEY (tenant_id,ticket_id) REFERENCES tickets(tenant_id,id),
    FOREIGN KEY (tenant_id,technician_id) REFERENCES workforce_profiles(tenant_id,id),
    CHECK (starts_at<ends_at AND isfinite(starts_at) AND isfinite(ends_at)),
    CONSTRAINT visit_no_overlap EXCLUDE USING gist
        (tenant_id WITH =, technician_id WITH =, buffered WITH &&)
        WHERE (status IN ('Booked','En route','On site'))
);
CREATE OR REPLACE FUNCTION visit_buffer() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    NEW.buffered := tstzrange(NEW.starts_at,NEW.ends_at+make_interval(mins=>NEW.buffer_minutes),'[)');
    RETURN NEW;
END $$;
DROP TRIGGER IF EXISTS set_visit_buffer ON visits;
CREATE TRIGGER set_visit_buffer BEFORE INSERT OR UPDATE ON visits
    FOR EACH ROW EXECUTE FUNCTION visit_buffer();
ALTER TABLE visits ENABLE ROW LEVEL SECURITY;
ALTER TABLE visits FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS desk ON visits;
CREATE POLICY desk ON visits TO sg_runtime USING (desk_allowed(tenant_id));
DROP POLICY IF EXISTS assigned ON visits;
CREATE POLICY assigned ON visits FOR SELECT TO sg_runtime USING (
    own_shift(tenant_id,technician_id) AND reassign_reason IS NULL AND status <> 'Canceled'
);
GRANT SELECT,INSERT,UPDATE(technician_id,starts_at,ends_at,buffer_minutes,area,status,version,reassign_reason) ON visits TO sg_runtime;

CREATE TABLE IF NOT EXISTS booking_requests (
    tenant_id uuid NOT NULL,
    actor uuid NOT NULL,
    operation text NOT NULL,
    id uuid NOT NULL,
    fingerprint text NOT NULL,
    response text NOT NULL,
    PRIMARY KEY(tenant_id,actor,operation,id),
    FOREIGN KEY (tenant_id,actor) REFERENCES memberships(tenant_id,id)
);
ALTER TABLE booking_requests ENABLE ROW LEVEL SECURITY;
ALTER TABLE booking_requests FORCE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS own_booking ON booking_requests;
CREATE POLICY own_booking ON booking_requests TO sg_runtime USING (
    desk_allowed(tenant_id) AND actor IN (SELECT id FROM memberships)
);
GRANT SELECT,INSERT ON booking_requests TO sg_runtime;

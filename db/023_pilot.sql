ALTER TABLE field_steps ADD COLUMN IF NOT EXISTS finished_at timestamptz;
DROP POLICY IF EXISTS field_timing ON field_steps;
CREATE POLICY field_timing ON field_steps FOR SELECT TO sg_migrate USING
    (tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
CREATE OR REPLACE FUNCTION record_finish() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
BEGIN
    IF NEW.status='Completed' THEN
        NEW.finished_at:=coalesce(nullif(current_setting('app.finished_at',true),'')::timestamptz,NEW.recorded);
        IF NOT isfinite(NEW.finished_at) OR NEW.finished_at>NEW.recorded OR
            NOT EXISTS(SELECT FROM field_steps WHERE visit_id=NEW.visit_id AND status='On site' AND recorded<=NEW.finished_at)
            THEN RAISE EXCEPTION 'invalid finish time' USING ERRCODE='22007'; END IF;
    END IF;
    RETURN NEW;
END $$;
REVOKE ALL ON FUNCTION record_finish() FROM PUBLIC;
DROP TRIGGER IF EXISTS field_timing ON field_steps;
CREATE TRIGGER field_timing BEFORE INSERT ON field_steps FOR EACH ROW EXECUTE FUNCTION record_finish();
CREATE INDEX IF NOT EXISTS ticket_first_booking ON ticket_entries(tenant_id,ticket_id,recorded) WHERE kind='Booked';
CREATE INDEX IF NOT EXISTS field_completion ON field_steps(tenant_id,finished_at) WHERE status='Completed';

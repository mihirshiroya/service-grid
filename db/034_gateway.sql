-- A source belongs to one ticket. The existing ticket_billed_once index
-- prevents rebilling that ticket. Reject duplicate links inside a snapshot.
CREATE FUNCTION validate_bill_snapshot() RETURNS trigger LANGUAGE plpgsql
 SET search_path=pg_catalog,public AS $$
DECLARE
 job jsonb:=NEW.snapshot::jsonb->'Job';
 lines jsonb:=(job->>'SourceJson')::jsonb->'lines';
BEGIN
 IF (job->>'Job')::uuid IS DISTINCT FROM NEW.ticket_id OR lines IS NULL THEN
   RAISE EXCEPTION 'Invalid invoice source' USING ERRCODE='23514';
 END IF;
 IF EXISTS(
    SELECT FROM jsonb_array_elements(nullif(lines,'null'::jsonb)) x
    GROUP BY (x->>'source')::uuid HAVING count(*)>1 OR (x->>'source')::uuid IS NULL
 ) THEN RAISE EXCEPTION 'Duplicate or missing source' USING ERRCODE='23514'; END IF;
 IF NEW.number IS NOT NULL AND NOT EXISTS(
    SELECT FROM bills WHERE tenant_id=NEW.tenant_id AND id=NEW.draft_id AND number IS NULL
    AND (ticket_id,series,financial_year,snapshot,taxable,central,state_tax,integrated,currency,due)
    =(NEW.ticket_id,NEW.series,NEW.financial_year,NEW.snapshot,NEW.taxable,NEW.central,NEW.state_tax,NEW.integrated,NEW.currency,NEW.due)
 ) THEN RAISE EXCEPTION 'Invoice differs from draft' USING ERRCODE='23514'; END IF;
 RETURN NEW;
END $$;
REVOKE ALL ON FUNCTION validate_bill_snapshot() FROM PUBLIC;
CREATE TRIGGER validate_bill_snapshot BEFORE INSERT ON bills FOR EACH ROW EXECUTE FUNCTION validate_bill_snapshot();

CREATE TABLE gateway_events(
 tenant_id uuid NOT NULL REFERENCES companies(tenant_id), id uuid DEFAULT gen_random_uuid(),
 account text NOT NULL, event_key text NOT NULL, kind text NOT NULL, entity text NOT NULL,
 amount_paise bigint NOT NULL CHECK(amount_paise>0), digest bytea NOT NULL,
 recorded timestamptz NOT NULL DEFAULT now(), PRIMARY KEY(tenant_id,id), UNIQUE(account,event_key));
ALTER TABLE gateway_events ENABLE ROW LEVEL SECURITY;
ALTER TABLE gateway_events FORCE ROW LEVEL SECURITY;
CREATE POLICY receive ON gateway_events FOR INSERT TO sg_runtime WITH CHECK(tenant_id=nullif(current_setting('app.tenant_id',true),'')::uuid);
CREATE POLICY review ON gateway_events FOR SELECT TO sg_runtime USING(finance_allowed(tenant_id));
GRANT SELECT,INSERT ON gateway_events TO sg_runtime;

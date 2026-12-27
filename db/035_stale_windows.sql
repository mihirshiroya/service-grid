CREATE OR REPLACE FUNCTION next_mail() RETURNS TABLE(event_id uuid,operation_id uuid,address text,
    subject text,body text,poll boolean)
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE d deliveries%ROWTYPE; v visits%ROWTYPE; customer customers%ROWTYPE; profile company_settings%ROWTYPE;
BEGIN
    SELECT j.* INTO v FROM visits j JOIN deliveries q ON (q.tenant_id,q.visit_id)=(j.tenant_id,j.id)
        WHERE q.status IN ('Queued','Submitted') AND q.due<=now()
        ORDER BY q.due,q.id LIMIT 1 FOR UPDATE OF j SKIP LOCKED;
    IF NOT FOUND THEN RETURN; END IF;
    SELECT * INTO d FROM deliveries WHERE visit_id=v.id AND status IN ('Queued','Submitted')
        AND due<=now() ORDER BY due,id LIMIT 1 FOR UPDATE;
    IF NOT FOUND THEN RETURN; END IF;
    IF d.status='Submitted' THEN RETURN QUERY SELECT d.id,d.operation,'','','',true; RETURN; END IF;
    IF v.version<>d.visit_version OR v.reassign_reason IS NOT NULL OR (d.action<>'CancelVisit' AND v.starts_at<=clock_timestamp()) THEN
        UPDATE deliveries SET status='Suppressed',version=version+1 WHERE id=d.id;
        RETURN;
    END IF;
    SELECT c.* INTO STRICT customer FROM customers c JOIN tickets t ON (c.tenant_id,c.id)=(t.tenant_id,t.customer_id)
        WHERE t.id=v.ticket_id;
    SELECT * INTO STRICT profile FROM company_settings;
    IF customer.preference<>'Email' OR customer.archived OR customer.email='' OR customer.email<>d.recipient
        OR coalesce(profile.support,'')='' THEN
        UPDATE deliveries SET status='Follow up',version=version+1 WHERE id=d.id;
        RETURN;
    END IF;
    RETURN QUERY SELECT d.id,d.operation,d.recipient,
        CASE d.action WHEN 'BookVisit' THEN 'Visit booked' WHEN 'MoveVisit' THEN 'Visit rescheduled' ELSE 'Visit canceled' END,
        concat_ws(E'\n',profile.legal_name,
            to_char(v.starts_at AT TIME ZONE profile.timezone,'YYYY-MM-DD HH24:MI')||' – '||
            to_char(v.ends_at AT TIME ZONE profile.timezone,'YYYY-MM-DD HH24:MI')||' '||profile.timezone,
            'Contact: '||profile.support),false;
END $$;

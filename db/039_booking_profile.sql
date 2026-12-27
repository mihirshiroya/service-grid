-- Hold the same profile lock used during leave approval. Read the calendar
-- and overlapping leave after acquiring the lock, in the caller's scope.
CREATE FUNCTION booking_profile(employee_id uuid,window_start timestamptz,window_end timestamptz)
RETURNS TABLE(schedule text,calendar text,absences text)
LANGUAGE plpgsql SECURITY INVOKER SET search_path=pg_catalog,public AS $$
DECLARE company uuid:=nullif(current_setting('app.tenant_id',true),'')::uuid;
BEGIN
 SELECT p.schedule INTO schedule FROM workforce_profiles p
 WHERE p.tenant_id=company AND p.id=employee_id FOR UPDATE;
 IF NOT EXISTS(SELECT FROM active_technicians() AS s(employee) WHERE s.employee=employee_id)
 THEN RETURN; END IF;
 calendar:=desk_calendar();
 SELECT coalesce(jsonb_agg(jsonb_build_object('Start',l.starts,'End',l.ends)),'[]'::jsonb)::text
 INTO absences FROM approved_leave l
 WHERE l.tenant_id=company AND l.employee=employee_id AND l.starts<window_end AND l.ends>window_start;
 RETURN NEXT;
END $$;
REVOKE ALL ON FUNCTION booking_profile(uuid,timestamptz,timestamptz) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION booking_profile(uuid,timestamptz,timestamptz) TO sg_runtime;

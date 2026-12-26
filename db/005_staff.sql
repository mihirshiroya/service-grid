ALTER TABLE memberships ADD COLUMN IF NOT EXISTS version bigint NOT NULL DEFAULT 1;

CREATE OR REPLACE FUNCTION staff_list()
RETURNS TABLE(member_id uuid, member_role text, enabled boolean, revision bigint)
LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
BEGIN
    PERFORM admin_actor();
    RETURN QUERY SELECT m.id,m.role,m.active,m.version FROM memberships m ORDER BY m.id;
END $$;

CREATE OR REPLACE FUNCTION change_staff(target uuid, assigned text, enabled boolean, expected bigint)
RETURNS uuid LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,public AS $$
DECLARE
    actor uuid;
    previous memberships%ROWTYPE;
BEGIN
    -- Serialize all changes to the active administrator set, including invitations.
    PERFORM 1 FROM companies FOR UPDATE;
    actor := admin_actor();
    SELECT * INTO previous FROM memberships WHERE id=target;
    IF NOT FOUND THEN RAISE EXCEPTION 'Missing' USING ERRCODE='SG404'; END IF;
    IF previous.version<>expected THEN RAISE EXCEPTION 'Stale' USING ERRCODE='SG412'; END IF;
    IF NOT (assigned='Administrator' AND enabled) AND NOT EXISTS(
        SELECT FROM memberships WHERE active AND role='Administrator' AND id<>target
    ) THEN RAISE EXCEPTION 'Last administrator' USING ERRCODE='SG409'; END IF;
    UPDATE memberships SET role=assigned,active=enabled,version=version+1 WHERE id=target;
    PERFORM record_event(actor,'employee.changed',jsonb_build_object(
        'member',target,'before',jsonb_build_object('role',previous.role,'active',previous.active),
        'after',jsonb_build_object('role',assigned,'active',enabled)));
    RETURN target;
END $$;
REVOKE ALL ON FUNCTION staff_list(),change_staff(uuid,text,boolean,bigint) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION staff_list(),change_staff(uuid,text,boolean,bigint) TO sg_runtime;

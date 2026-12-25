-- Changes of content that staff approved already (findings R2 of the Module 2 review, decision C47). The approved version
-- stays public and unchanged while a material change waits for staff.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- change: the new values of a material change to something public, or null for the first check of a draft. current: what
-- others saw when the change was sent, with the members of content, so staff can compare both. Another change replaces a
-- waiting one and gets an id of its own, so a decision never reaches a text that staff did not read.
ALTER TABLE wecan.content_checks
    ADD COLUMN change jsonb,
    ADD COLUMN current jsonb,
    ADD CONSTRAINT content_checks_change CHECK ((change IS NULL) = (current IS NULL));

-- The venue as it was when the event went public or staff last approved a change. Small corrections are compared with it, so
-- several of them cannot lead to another address.
ALTER TABLE wecan.events ADD COLUMN checked_venue text;
UPDATE wecan.events SET checked_venue = venue WHERE published_at IS NOT NULL;
CREATE FUNCTION wecan.note_checked_venue()
RETURNS trigger
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    NEW.checked_venue := NEW.venue;
    RETURN NEW;
END $$;
REVOKE ALL ON FUNCTION wecan.note_checked_venue() FROM PUBLIC;
CREATE TRIGGER note_checked_venue BEFORE UPDATE OF state ON wecan.events
    FOR EACH ROW WHEN (OLD.state < 3 AND NEW.state = 3) EXECUTE FUNCTION wecan.note_checked_venue();

-- The text of something public changes only through a decision of staff. The functions of this schema run as its owner, and
-- no role of a feature is a member of it, so a mistake in the application cannot publish around the check.
CREATE FUNCTION wecan.guard_checked_content()
RETURNS trigger
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    IF NOT pg_has_role(current_user, (SELECT relowner FROM pg_class WHERE oid = TG_RELID), 'USAGE') THEN
        RAISE EXCEPTION 'A change of public content needs a check by staff.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END $$;
REVOKE ALL ON FUNCTION wecan.guard_checked_content() FROM PUBLIC;
CREATE TRIGGER guard_checked_content
    BEFORE UPDATE OF title, description, category_code, online_link, place_id, area_code ON wecan.events
    FOR EACH ROW WHEN (OLD.state = 3
        AND (OLD.title, OLD.description, OLD.category_code, OLD.online_link, OLD.place_id, OLD.area_code)
            IS DISTINCT FROM (NEW.title, NEW.description, NEW.category_code, NEW.online_link, NEW.place_id, NEW.area_code))
    EXECUTE FUNCTION wecan.guard_checked_content();
-- Fewer people may see a community at once. More only after a check, because its members wrote for a smaller circle.
CREATE TRIGGER guard_checked_content
    BEFORE UPDATE OF name, description, rules, category_code, scope, area_code, visibility ON wecan.communities
    FOR EACH ROW WHEN (OLD.state = 3
        AND ((OLD.name, OLD.description, OLD.rules, OLD.category_code, OLD.scope, OLD.area_code)
                IS DISTINCT FROM (NEW.name, NEW.description, NEW.rules, NEW.category_code, NEW.scope, NEW.area_code)
             OR NEW.visibility < OLD.visibility))
    EXECUTE FUNCTION wecan.guard_checked_content();
-- Until now a listing left the list with a changed text. Now the approved one stays there.
DROP TRIGGER recheck_opportunity ON wecan.opportunities;
DROP FUNCTION wecan.recheck_opportunity();
CREATE TRIGGER guard_checked_content
    BEFORE UPDATE OF title, description, category_code, arrangement, area_code ON wecan.opportunities
    FOR EACH ROW WHEN (OLD.state = 3
        AND (OLD.title, OLD.description, OLD.category_code, OLD.arrangement, OLD.area_code)
            IS DISTINCT FROM (NEW.title, NEW.description, NEW.category_code, NEW.arrangement, NEW.area_code))
    EXECUTE FUNCTION wecan.guard_checked_content();

-- kind 49: staff approved a change of a community, 50: refused it, 51 and 52: the same for an event, 53 and 54: for a
-- listing, 55: an event started before staff decided about its change, 56: a community of the recipient changed, 57: a
-- listing that the recipient applied to changed. Registered people get kind 31.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 57);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 57);

-- Sends a material change of something public to staff. An earlier one that still waits is replaced. The same change sent
-- again keeps its place, and only the copies are brought up to date with what applied at once, such as a new time.
CREATE FUNCTION wecan.propose_change(kind smallint, target uuid, owner uuid, new_values jsonb, copy jsonb,
                                     shown jsonb, moment timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    PERFORM FROM wecan.communities WHERE kind = 8 AND id = target AND state = 3
    UNION ALL SELECT FROM wecan.events WHERE kind = 11 AND id = target AND state = 3
    UNION ALL SELECT FROM wecan.opportunities WHERE kind = 13 AND id = target AND state = 3;
    IF NOT FOUND OR new_values IS NULL THEN
        RAISE EXCEPTION 'Only public content has changes to check.';
    END IF;
    UPDATE wecan.content_checks SET content = copy, current = shown
    WHERE target_type = kind AND target_id = target AND decided_at IS NULL AND owner_id = owner AND change = new_values;
    IF FOUND THEN
        RETURN;
    END IF;
    PERFORM wecan.withdraw_change(kind, target);
    INSERT INTO wecan.content_checks (id, target_type, target_id, owner_id, content, change, current, sent_at)
    VALUES (gen_random_uuid(), kind, target, owner, copy, new_values, shown, moment);
END $$;

-- Drops a waiting change, and the reason why staff refused the one before, which a new or a dropped change answers.
CREATE FUNCTION wecan.withdraw_change(kind smallint, target uuid)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    DELETE FROM wecan.content_checks
    WHERE target_type = kind AND target_id = target AND decided_at IS NULL AND change IS NOT NULL;
    UPDATE wecan.communities SET refusal = NULL WHERE kind = 8 AND id = target AND state = 3 AND refusal IS NOT NULL;
    UPDATE wecan.events SET refusal = NULL WHERE kind = 11 AND id = target AND state = 3 AND refusal IS NOT NULL;
    UPDATE wecan.opportunities SET refusal = NULL WHERE kind = 13 AND id = target AND state = 3 AND refusal IS NOT NULL;
$$;

-- The change that waits, for those who may change the record, with the time when it was sent. Null without one.
CREATE FUNCTION wecan.waiting_change(kind smallint, target uuid)
RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT change || jsonb_build_object('sentAt', sent_at) FROM wecan.content_checks
    WHERE target_type = kind AND target_id = target AND decided_at IS NULL AND change IS NOT NULL
$$;

-- A change of an event that started is not decided any more. Its organizer is told.
CREATE FUNCTION wecan.expire_event_change(event uuid, moment timestamptz)
RETURNS boolean
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    WITH dropped AS (
        DELETE FROM wecan.content_checks k USING wecan.events e
        WHERE e.id = event AND e.starts_at <= moment AND k.target_type = 11 AND k.target_id = event
          AND k.decided_at IS NULL AND k.change IS NOT NULL
        RETURNING k.owner_id
    ), told AS (
        INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
        SELECT 55, owner_id, event, false, moment FROM dropped RETURNING 1
    )
    SELECT EXISTS (SELECT FROM told)
$$;

-- Takes over an approved change, or keeps the approved version with the reason of the refusal. Those who take part learn of
-- it, and may leave. Runs only inside wecan.decide_check, which holds the locks.
CREATE FUNCTION wecan.apply_change(item wecan.content_checks, approved boolean, message text, moment timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    new_values jsonb := item.change;
    notice smallint := CASE item.target_type WHEN 8 THEN 56 WHEN 11 THEN 31 WHEN 13 THEN 57 END;
BEGIN
    IF NOT approved THEN
        UPDATE wecan.communities SET refusal = message WHERE item.target_type = 8 AND id = item.target_id;
        UPDATE wecan.events SET refusal = message WHERE item.target_type = 11 AND id = item.target_id;
        UPDATE wecan.opportunities SET refusal = message WHERE item.target_type = 13 AND id = item.target_id;
        RETURN;
    END IF;
    CASE item.target_type
    WHEN 8 THEN
        UPDATE wecan.communities
        SET name = new_values->>'name', description = new_values->>'description', rules = new_values->>'rules',
            category_code = new_values->>'category', scope = (new_values->>'scope')::smallint,
            area_code = new_values->>'areaCode', visibility = (new_values->>'visibility')::smallint, refusal = NULL,
            updated_at = greatest(updated_at, moment)
        WHERE id = item.target_id;
    WHEN 11 THEN
        UPDATE wecan.events
        SET title = new_values->>'title', description = new_values->>'description',
            category_code = new_values->>'category', area_code = new_values->>'areaCode',
            venue = new_values->>'venue', checked_venue = new_values->>'venue',
            place_id = (new_values->>'placeId')::uuid, online_link = new_values->>'onlineLink', refusal = NULL,
            updated_at = greatest(updated_at, moment)
        WHERE id = item.target_id;
    WHEN 13 THEN
        UPDATE wecan.opportunities
        SET title = new_values->>'title', description = new_values->>'description',
            category_code = new_values->>'category', arrangement = (new_values->>'arrangement')::smallint,
            area_code = new_values->>'areaCode', refusal = NULL, updated_at = greatest(updated_at, moment)
        WHERE id = item.target_id;
        DELETE FROM wecan.opportunity_skills
        WHERE opportunity_id = item.target_id AND NOT new_values->'skills' ? skill_code;
        INSERT INTO wecan.opportunity_skills (opportunity_id, skill_code)
        SELECT item.target_id, code FROM jsonb_array_elements_text(new_values->'skills') code
        ON CONFLICT DO NOTHING;
    END CASE;
    -- The one before of the same kind is replaced, so several changes are one notification.
    INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
    SELECT notice, p.id, item.target_id, w.is_withdrawal, moment
    FROM wecan.takes_part(item.target_type, item.target_id) p(id)
    CROSS JOIN (VALUES (true), (false)) w(is_withdrawal)
    WHERE p.id <> item.owner_id
    ORDER BY w.is_withdrawal DESC, p.id;
END $$;

-- Who is told about a change: members, registered people, and applicants who wait or were accepted.
CREATE FUNCTION wecan.takes_part(kind smallint, target uuid)
RETURNS SETOF uuid
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT user_id FROM wecan.community_members WHERE kind = 8 AND community_id = target AND state = 2
    UNION ALL
    SELECT user_id FROM wecan.event_registrations WHERE kind = 11 AND event_id = target AND state = 1
    UNION ALL
    SELECT applicant_id FROM wecan.opportunity_applications
    WHERE kind = 13 AND opportunity_id = target AND state IN (1, 2)
$$;
CREATE FUNCTION wecan.guard_checked_skills()
RETURNS trigger
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    skill wecan.opportunity_skills := CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
BEGIN
    IF NOT pg_has_role(current_user, (SELECT relowner FROM pg_class WHERE oid = TG_RELID), 'USAGE')
       AND EXISTS (SELECT FROM wecan.opportunities WHERE id = skill.opportunity_id AND state = 3) THEN
        RAISE EXCEPTION 'A change of public content needs a check by staff.' USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN skill;
END $$;
REVOKE ALL ON FUNCTION wecan.guard_checked_skills() FROM PUBLIC;
CREATE TRIGGER guard_checked_skills BEFORE INSERT OR UPDATE OR DELETE ON wecan.opportunity_skills
    FOR EACH ROW EXECUTE FUNCTION wecan.guard_checked_skills();

-- A change of a community goes with the right to make it, and with the community itself.
CREATE FUNCTION wecan.drop_community_change()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    IF TG_TABLE_NAME = 'communities' THEN
        PERFORM wecan.withdraw_check(8::smallint, NEW.id);
    ELSE
        DELETE FROM wecan.content_checks
        WHERE target_type = 8 AND target_id = OLD.community_id AND owner_id = OLD.user_id AND decided_at IS NULL
          AND change IS NOT NULL;
    END IF;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.drop_community_change() FROM PUBLIC;
CREATE TRIGGER drop_community_change AFTER UPDATE OF state ON wecan.communities
    FOR EACH ROW WHEN (OLD.state = 3 AND NEW.state <> 3) EXECUTE FUNCTION wecan.drop_community_change();
CREATE TRIGGER drop_community_change AFTER UPDATE OF role, state ON wecan.community_members
    FOR EACH ROW WHEN (OLD.role >= 3 AND (NEW.role < 3 OR NEW.state <> 2))
    EXECUTE FUNCTION wecan.drop_community_change();
CREATE TRIGGER drop_community_change_with_member AFTER DELETE ON wecan.community_members
    FOR EACH ROW WHEN (OLD.role >= 3) EXECUTE FUNCTION wecan.drop_community_change();

-- As before, now also for changes. The people who are told are locked with the owner and in one order, before the record,
-- as the changes of a feature do.
CREATE OR REPLACE FUNCTION wecan.decide_check(check_id uuid, approved boolean, message text, staff uuid,
                                              moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    item wecan.content_checks;
    public_state smallint;
BEGIN
    SELECT * INTO item FROM wecan.content_checks WHERE id = check_id;
    public_state := CASE WHEN item.change IS NULL THEN 2 ELSE 3 END;
    IF item.change IS NOT NULL AND approved THEN
        PERFORM FROM wecan.users
        WHERE id = item.owner_id OR id IN (SELECT wecan.takes_part(item.target_type, item.target_id))
        ORDER BY id FOR KEY SHARE;
    END IF;
    PERFORM FROM wecan.users WHERE id = item.owner_id AND status = 1 FOR SHARE;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    CASE item.target_type
    WHEN 8 THEN
        PERFORM FROM wecan.communities WHERE id = item.target_id AND state = public_state FOR UPDATE;
    WHEN 11 THEN
        PERFORM FROM wecan.events
        WHERE id = item.target_id AND state = public_state AND starts_at > moment FOR UPDATE;
    WHEN 13 THEN
        PERFORM FROM wecan.opportunities
        WHERE id = item.target_id AND state = public_state AND (closes_at IS NULL OR closes_at > moment) FOR UPDATE;
    END CASE;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    -- The row is read again here. One that was replaced or taken back in between is gone, and nothing is decided.
    UPDATE wecan.content_checks
    SET decided_at = greatest(moment, sent_at), decided_by = staff, is_approved = approved
    WHERE id = check_id AND decided_at IS NULL
    RETURNING * INTO item;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    IF item.change IS NOT NULL THEN
        PERFORM wecan.apply_change(item, approved, message, moment);
        RETURN true;
    END IF;
    CASE item.target_type
    WHEN 8 THEN
        UPDATE wecan.communities
        SET state = CASE WHEN approved THEN 3 ELSE 1 END,
            opened_at = CASE WHEN approved THEN greatest(moment, created_at) END,
            refusal = CASE WHEN approved THEN NULL ELSE message END
        WHERE id = item.target_id AND state = 2;
    WHEN 11 THEN
        UPDATE wecan.events
        SET state = CASE WHEN approved THEN 3 ELSE 1 END,
            published_at = CASE WHEN approved THEN greatest(moment, created_at) END,
            reminder_at = CASE WHEN approved THEN wecan.reminder_time(starts_at, moment) END,
            refusal = CASE WHEN approved THEN NULL ELSE message END
        WHERE id = item.target_id AND state = 2;
    WHEN 13 THEN
        UPDATE wecan.opportunities
        SET state = CASE WHEN approved THEN 3 ELSE 1 END,
            published_at = CASE WHEN approved THEN coalesce(published_at, greatest(moment, created_at))
                                ELSE published_at END,
            reminder_at = CASE WHEN approved
                               THEN wecan.reminder_time(coalesce(closes_at, moment + interval '60 days'), moment) END,
            refusal = CASE WHEN approved THEN NULL ELSE message END
        WHERE id = item.target_id AND state = 2;
    END CASE;
    RETURN FOUND;
END $$;

REVOKE ALL ON FUNCTION wecan.propose_change(smallint, uuid, uuid, jsonb, jsonb, jsonb, timestamptz) FROM PUBLIC;
REVOKE ALL ON FUNCTION wecan.withdraw_change(smallint, uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION wecan.waiting_change(smallint, uuid) FROM PUBLIC;
REVOKE ALL ON FUNCTION wecan.expire_event_change(uuid, timestamptz) FROM PUBLIC;
REVOKE ALL ON FUNCTION wecan.apply_change(wecan.content_checks, boolean, text, timestamptz) FROM PUBLIC;
REVOKE ALL ON FUNCTION wecan.takes_part(smallint, uuid) FROM PUBLIC;

COMMIT;

-- Activities and events for the Plans page of the app (decision C52): a draft is saved once however often the app sends it,
-- an organizer learns beforehand whether staff will check an event, and people who take part learn what changed.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- client_id: given by the app, the same for every attempt to save one draft. Older rows and apps have none.
ALTER TABLE wecan.activities ADD COLUMN client_id uuid;
CREATE UNIQUE INDEX activities_client ON wecan.activities (host_id, client_id) WHERE client_id IS NOT NULL;
ALTER TABLE wecan.events ADD COLUMN client_id uuid;
CREATE UNIQUE INDEX events_client ON wecan.events (organizer_id, client_id) WHERE client_id IS NOT NULL;

-- changes: what changed in a plan, as a sum of 1 the time, 2 the place, 4 the online link and 8 the title, description or
-- category. Only for kind 15 and 31. An event with it replaces the earlier notification of its kind, recipient and plan,
-- and takes over what that one said while it was unread.
ALTER TABLE wecan.outbox_events
    ADD COLUMN changes smallint,
    ADD CONSTRAINT outbox_events_changes CHECK (changes IS NULL
        OR (changes BETWEEN 1 AND 15 AND kind IN (15, 31) AND NOT is_withdrawal));
ALTER TABLE wecan.notifications
    ADD COLUMN changes smallint,
    ADD CONSTRAINT notifications_changes CHECK (changes IS NULL OR (changes BETWEEN 1 AND 15 AND kind IN (15, 31)));

-- Whether staff check the next event of a person before others see it (decision C17): until one was public, and again
-- after staff removed one.
CREATE FUNCTION wecan.checks_events_of(organizer uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT NOT EXISTS (SELECT FROM wecan.events o
                       WHERE o.organizer_id = organizer AND o.published_at IS NOT NULL AND o.removed_at IS NULL
                         AND o.published_at > coalesce((SELECT max(r.removed_at) FROM wecan.events r
                                                        WHERE r.organizer_id = organizer), '-infinity'))
$$;
REVOKE ALL ON FUNCTION wecan.checks_events_of(uuid) FROM PUBLIC;

-- As before, with the rule above in one place.
CREATE OR REPLACE FUNCTION wecan.publish_event(event uuid, moment timestamptz)
RETURNS boolean
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    WITH opened AS (
        UPDATE wecan.events e
        SET state = 3, published_at = greatest(moment, created_at), refusal = NULL,
            reminder_at = wecan.reminder_time(starts_at, moment)
        WHERE e.id = event AND e.state = 1 AND e.starts_at > moment AND NOT wecan.checks_events_of(e.organizer_id)
        RETURNING 1
    )
    SELECT EXISTS (SELECT FROM opened)
$$;

-- As before, now saying what changed in an event.
CREATE OR REPLACE FUNCTION wecan.apply_change(item wecan.content_checks, approved boolean, message text, moment timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    new_values jsonb := item.change;
    notice smallint := CASE item.target_type WHEN 8 THEN 56 WHEN 11 THEN 31 WHEN 13 THEN 57 END;
    changed smallint;
BEGIN
    IF NOT approved THEN
        UPDATE wecan.communities SET refusal = message WHERE item.target_type = 8 AND id = item.target_id;
        UPDATE wecan.events SET refusal = message WHERE item.target_type = 11 AND id = item.target_id;
        UPDATE wecan.opportunities SET refusal = message WHERE item.target_type = 13 AND id = item.target_id;
        RETURN;
    END IF;
    IF item.target_type = 11 THEN
        SELECT nullif(CASE WHEN (e.area_code, e.venue, e.place_id) IS DISTINCT FROM
                                (new_values->>'areaCode', new_values->>'venue', (new_values->>'placeId')::uuid)
                           THEN 2 ELSE 0 END
                      + CASE WHEN e.online_link IS DISTINCT FROM new_values->>'onlineLink' THEN 4 ELSE 0 END
                      + CASE WHEN (e.title, e.description, e.category_code) IS DISTINCT FROM
                                  (new_values->>'title', new_values->>'description', new_values->>'category')
                             THEN 8 ELSE 0 END, 0)
        INTO changed FROM wecan.events e WHERE e.id = item.target_id;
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
    -- The one before of the same kind is replaced, so several changes are one notification. One that says what changed
    -- replaces it by itself.
    INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at, changes)
    SELECT notice, p.id, item.target_id, w.is_withdrawal, moment, changed
    FROM wecan.takes_part(item.target_type, item.target_id) p(id)
    CROSS JOIN (VALUES (true), (false)) w(is_withdrawal)
    WHERE p.id <> item.owner_id AND (changed IS NULL OR NOT w.is_withdrawal)
    ORDER BY w.is_withdrawal DESC, p.id;
END $$;

COMMIT;

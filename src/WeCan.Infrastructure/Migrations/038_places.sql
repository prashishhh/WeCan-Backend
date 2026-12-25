-- Places to go (step D13; Discovery requirements section 10, decisions C19, C29, C31 and C33).
--
-- Entries come from OpenStreetMap, and the team adds and corrects them. The three parts are kept apart: what the source
-- says, what the team changed, and what people see, which is the first with the second on top. A refresh therefore never
-- overwrites a correction, and the licence of each part stays clear.
BEGIN;
SET LOCAL lock_timeout = '5s';

CREATE TABLE wecan.place_categories (
    code text COLLATE "C" PRIMARY KEY CHECK (code ~ '^[a-z0-9]+(-[a-z0-9]+)*$' AND length(code) <= 60),
    name_en text NOT NULL,
    name_ne text NOT NULL,
    is_active boolean NOT NULL DEFAULT true
);
INSERT INTO wecan.place_categories (code, name_en, name_ne) VALUES
    ('attraction', 'Sights and monuments', 'दर्शनीय स्थल'),
    ('cafe', 'Cafés', 'क्याफे'),
    ('community-centre', 'Community centres', 'सामुदायिक भवन'),
    ('coworking', 'Coworking spaces', 'सहकार्य स्थल'),
    ('culture', 'Museums, art and theatre', 'सङ्ग्रहालय, कला र नाट्यशाला'),
    ('fitness', 'Fitness centres', 'फिटनेस केन्द्र'),
    ('library', 'Libraries', 'पुस्तकालय'),
    ('park', 'Parks and gardens', 'पार्क र बगैँचा'),
    ('restaurant', 'Restaurants', 'रेस्टुरेन्ट'),
    ('shopping', 'Markets and malls', 'बजार र मल'),
    ('sports', 'Sports grounds', 'खेलकुद स्थल'),
    ('viewpoint', 'Viewpoints', 'दृश्यावलोकन स्थल');

-- What people see. source: 1 OpenStreetMap, 2 the team. state: 1 draft, 2 listed, 3 needs checking, because the source
-- does not have it any more, 4 hidden by staff. Only a listed place is shown. A place is never deleted, because plans and
-- saved items refer to it. The area follows from the position. checked_at: when staff last looked at it.
CREATE TABLE wecan.places (
    id uuid PRIMARY KEY,
    source smallint NOT NULL CHECK (source BETWEEN 1 AND 2),
    state smallint NOT NULL CHECK (state BETWEEN 1 AND 4),
    name text NOT NULL CHECK (name ~ '[^[:space:]]' AND length(name) <= 120),
    category_code text COLLATE "C" NOT NULL REFERENCES wecan.place_categories ON DELETE RESTRICT,
    address text CHECK (address ~ '[^[:space:]]' AND length(address) <= 200),
    area_code text COLLATE "C" NOT NULL REFERENCES wecan.areas ON DELETE RESTRICT,
    latitude numeric(7, 5) NOT NULL CHECK (latitude BETWEEN -90 AND 90),
    longitude numeric(8, 5) NOT NULL CHECK (longitude BETWEEN -180 AND 180),
    opening_hours text CHECK (opening_hours ~ '[^[:space:]]' AND length(opening_hours) <= 255),
    facilities text[] NOT NULL DEFAULT '{}'
        CHECK (facilities <@ ARRAY['outdoor_seating', 'toilets', 'wheelchair', 'wifi']),
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL CHECK (updated_at >= created_at),
    checked_at timestamptz,
    CHECK (source = 2 OR state <> 1),
    CHECK (source = 1 OR state <> 3),
    CHECK (source = 1 OR checked_at IS NOT NULL)
);
CREATE INDEX places_area_idx ON wecan.places(area_code, name, id) WHERE state = 2;
CREATE INDEX places_name_idx ON wecan.places(name, id);

-- What OpenStreetMap says about a place, as the last refresh that changed it found it. external_id: node/, way/ or
-- relation/ and a number. content: name, category, address, area, latitude, longitude, openingHours and facilities.
-- missing_since: the first refresh that did not find it.
CREATE TABLE wecan.place_source_entries (
    place_id uuid PRIMARY KEY REFERENCES wecan.places ON DELETE CASCADE,
    external_id text COLLATE "C" NOT NULL UNIQUE CHECK (external_id ~ '^(node|way|relation)/[0-9]{1,19}$'),
    content jsonb NOT NULL CHECK (jsonb_typeof(content) = 'object'),
    changed_at timestamptz NOT NULL,
    missing_since timestamptz
);

-- What the team changed about an entry of OpenStreetMap. changes holds the new values by field, where null takes a value
-- away. replaced holds what the source said when the team decided. news_since: the source says something else since, so
-- staff look at it again.
CREATE TABLE wecan.place_corrections (
    place_id uuid PRIMARY KEY REFERENCES wecan.place_source_entries ON DELETE CASCADE,
    changes jsonb NOT NULL CHECK (jsonb_typeof(changes) = 'object' AND changes <> '{}'),
    replaced jsonb NOT NULL CHECK (jsonb_typeof(replaced) = 'object'),
    corrected_by uuid NOT NULL REFERENCES wecan.staff_accounts ON DELETE RESTRICT,
    corrected_at timestamptz NOT NULL,
    news_since timestamptz
);

-- One row for each attempt to read the source. outcome: 1 done, 2 refused, because far too much was missing, 3 failed.
-- An attempt without an outcome is still running, or its server stopped.
CREATE TABLE wecan.place_refreshes (
    id uuid PRIMARY KEY,
    started_at timestamptz NOT NULL,
    finished_at timestamptz CHECK (finished_at >= started_at),
    outcome smallint CHECK (outcome BETWEEN 1 AND 3),
    added integer NOT NULL DEFAULT 0,
    changed integer NOT NULL DEFAULT 0,
    missing integer NOT NULL DEFAULT 0,
    CHECK ((finished_at IS NULL) = (outcome IS NULL))
);
CREATE INDEX place_refreshes_started_idx ON wecan.place_refreshes(started_at DESC);

-- What people see of the listed places. checked_at: the last refresh that found it, or a later look of the team.
CREATE VIEW wecan.listed_places AS
SELECT p.id, p.source, p.name, p.category_code, p.address, p.area_code, p.latitude, p.longitude, p.opening_hours,
       p.facilities, e.external_id,
       greatest(p.checked_at, CASE WHEN e.place_id IS NOT NULL AND e.missing_since IS NULL THEN r.done_at END,
                e.changed_at) AS checked_at
FROM wecan.places p
LEFT JOIN wecan.place_source_entries e ON e.place_id = p.id
LEFT JOIN (SELECT max(started_at) AS done_at FROM wecan.place_refreshes WHERE outcome = 1) r ON true
WHERE p.state = 2;

-- The name of a place, by which the next page of a list continues, also after the place left the list.
CREATE FUNCTION wecan.place_name(place uuid)
RETURNS text
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT name FROM wecan.places WHERE id = place
$$;
REVOKE ALL ON FUNCTION wecan.place_name(uuid) FROM PUBLIC;

-- Starts a refresh when one is due: the last good one is older than every, and no attempt was made within again. Several
-- servers may ask at once, and one gets the turn. Returns null when nothing is due.
CREATE FUNCTION wecan.begin_place_refresh(every interval, again interval, moment timestamptz)
RETURNS uuid
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    turn uuid;
BEGIN
    PERFORM pg_advisory_xact_lock(hashtextextended('place-refresh', 0));
    INSERT INTO wecan.place_refreshes (id, started_at)
    SELECT gen_random_uuid(), moment
    WHERE NOT EXISTS (SELECT FROM wecan.place_refreshes
                      WHERE started_at > moment - CASE WHEN outcome = 1 THEN every ELSE again END)
    RETURNING id INTO turn;
    RETURN turn;
END $$;
REVOKE ALL ON FUNCTION wecan.begin_place_refresh(interval, interval, timestamptz) FROM PUBLIC;

-- Puts the corrections of the team on top of what the source says, and shows the result.
CREATE FUNCTION wecan.show_places(wanted uuid[], moment timestamptz)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    UPDATE wecan.places p
    SET name = s.v->>'name', category_code = s.v->>'category', address = s.v->>'address', area_code = s.v->>'area',
        latitude = (s.v->>'latitude')::numeric, longitude = (s.v->>'longitude')::numeric,
        opening_hours = s.v->>'openingHours',
        facilities = ARRAY(SELECT f FROM jsonb_array_elements_text(s.v->'facilities') f ORDER BY f),
        updated_at = greatest(moment, p.created_at)
    FROM (SELECT e.place_id, e.content || coalesce(c.changes, '{}') AS v
          FROM wecan.place_source_entries e LEFT JOIN wecan.place_corrections c ON c.place_id = e.place_id
          WHERE e.place_id = ANY(wanted)) s
    WHERE p.id = s.place_id
$$;
REVOKE ALL ON FUNCTION wecan.show_places(uuid[], timestamptz) FROM PUBLIC;

-- Applies one complete reading of the source and closes the attempt. external_ids and contents belong together.
--   A new entry is listed, unless it lies outside Nepal.
--   A changed one is shown with the corrections of the team still on top. Where it differs in a corrected field, staff
--   look at it. A correction that the source has taken over is done.
--   A missing one is taken off the list until it returns or staff list it. A hidden one stays hidden.
-- A reading without entries, or with less than 70% of the known ones, is more likely broken than true. It changes nothing.
CREATE FUNCTION wecan.refresh_places(refresh uuid, external_ids text[], contents jsonb[], moment timestamptz)
RETURNS TABLE (new_outcome smallint, new_added integer, new_changed integer, new_missing integer)
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    touched uuid[];
    gone uuid[];
BEGIN
    PERFORM FROM wecan.place_refreshes r WHERE r.id = refresh AND r.outcome IS NULL FOR UPDATE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'this refresh is over';
    END IF;
    -- A correction by staff and a refresh of the same entry take turns.
    PERFORM pg_advisory_xact_lock(hashtextextended('places', 0));
    new_outcome := 1;
    new_added := 0;
    new_changed := 0;
    new_missing := 0;
    IF cardinality(external_ids) = 0
       OR (SELECT count(*) FROM wecan.place_source_entries e
           WHERE e.missing_since IS NULL AND e.external_id = ANY(external_ids)) * 10
          < (SELECT count(*) FROM wecan.place_source_entries e WHERE e.missing_since IS NULL) * 7 THEN
        new_outcome := 2;
    ELSE
        WITH changed AS (
            SELECT e.place_id, i.content || jsonb_build_object('area',
                       CASE WHEN e.content->'latitude' = i.content->'latitude'
                                 AND e.content->'longitude' = i.content->'longitude' THEN e.content->>'area'
                            ELSE coalesce(wecan.area_at((i.content->>'latitude')::numeric,
                                                        (i.content->>'longitude')::numeric), e.content->>'area') END)
                       AS content
            FROM unnest(external_ids, contents) i(external_id, content)
            JOIN wecan.place_source_entries e ON e.external_id = i.external_id
            WHERE e.content - 'area' IS DISTINCT FROM i.content
        ), saved AS (
            UPDATE wecan.place_source_entries e SET content = c.content, changed_at = moment
            FROM changed c WHERE e.place_id = c.place_id
            RETURNING e.place_id
        )
        SELECT coalesce(array_agg(place_id), '{}') INTO touched FROM saved;
        new_changed := cardinality(touched);

        DELETE FROM wecan.place_corrections c USING wecan.place_source_entries e
        WHERE c.place_id = ANY(touched) AND e.place_id = c.place_id
          AND e.content = e.content || c.changes;
        UPDATE wecan.place_corrections c SET news_since = CASE WHEN d.differs THEN coalesce(c.news_since, moment) END
        FROM (SELECT x.place_id, EXISTS (SELECT FROM jsonb_object_keys(x.changes) k
                                         WHERE e.content->k IS DISTINCT FROM x.replaced->k) AS differs
              FROM wecan.place_corrections x JOIN wecan.place_source_entries e ON e.place_id = x.place_id
              WHERE x.place_id = ANY(touched)) d
        WHERE c.place_id = d.place_id;
        PERFORM wecan.show_places(touched, moment);

        WITH fresh AS (
            SELECT gen_random_uuid() AS id, i.external_id, i.content,
                   wecan.area_at((i.content->>'latitude')::numeric, (i.content->>'longitude')::numeric) AS area
            FROM unnest(external_ids, contents) i(external_id, content)
            WHERE NOT EXISTS (SELECT FROM wecan.place_source_entries e WHERE e.external_id = i.external_id)
        ), listed AS (
            INSERT INTO wecan.places (id, source, state, name, category_code, address, area_code, latitude, longitude,
                                      opening_hours, facilities, created_at, updated_at)
            SELECT id, 1, 2, content->>'name', content->>'category', content->>'address', area,
                   (content->>'latitude')::numeric, (content->>'longitude')::numeric, content->>'openingHours',
                   ARRAY(SELECT f FROM jsonb_array_elements_text(content->'facilities') f ORDER BY f), moment, moment
            FROM fresh WHERE area IS NOT NULL
        ), kept AS (
            INSERT INTO wecan.place_source_entries (place_id, external_id, content, changed_at)
            SELECT id, external_id, content || jsonb_build_object('area', area), moment
            FROM fresh WHERE area IS NOT NULL
            RETURNING 1
        )
        SELECT count(*) INTO new_added FROM kept;

        WITH back AS (
            UPDATE wecan.place_source_entries e SET missing_since = NULL
            WHERE e.missing_since IS NOT NULL AND e.external_id = ANY(external_ids)
            RETURNING e.place_id
        )
        UPDATE wecan.places p SET state = 2, updated_at = moment FROM back WHERE p.id = back.place_id AND p.state = 3;

        WITH lost AS (
            UPDATE wecan.place_source_entries e SET missing_since = moment
            WHERE e.missing_since IS NULL AND NOT e.external_id = ANY(external_ids)
            RETURNING e.place_id
        )
        SELECT coalesce(array_agg(place_id), '{}') INTO gone FROM lost;
        new_missing := cardinality(gone);
        UPDATE wecan.places p SET state = 3, updated_at = moment WHERE p.id = ANY(gone) AND p.state = 2;
    END IF;
    UPDATE wecan.place_refreshes r
    SET finished_at = greatest(moment, r.started_at), outcome = new_outcome, added = new_added, changed = new_changed,
        missing = new_missing
    WHERE r.id = refresh;
    RETURN NEXT;
END $$;
REVOKE ALL ON FUNCTION wecan.refresh_places(uuid, text[], jsonb[], timestamptz) FROM PUBLIC;

-- Reports about a place. It belongs to nobody, so such a report and its case name no person.
ALTER TABLE wecan.reports
    ALTER COLUMN subject_id DROP NOT NULL,
    DROP CONSTRAINT reports_target_type_check,
    ADD CONSTRAINT reports_target_type_check CHECK (target_type BETWEEN 1 AND 12),
    ADD CONSTRAINT reports_person CHECK ((target_type = 12) = (subject_id IS NULL));
-- outcome 4: staff corrected or hid the place.
ALTER TABLE wecan.report_cases
    ALTER COLUMN subject_id DROP NOT NULL,
    ADD CONSTRAINT report_cases_person CHECK ((target_type = 12) = (subject_id IS NULL)),
    DROP CONSTRAINT report_cases_outcome_check,
    ADD CONSTRAINT report_cases_outcome_check CHECK (outcome BETWEEN 1 AND 4);

-- Type 12 is a listed place. The rest is as before.
CREATE OR REPLACE FUNCTION wecan.report_target(reporter uuid, target_type smallint, target_id uuid)
RETURNS TABLE (subject_id uuid, content_copy jsonb)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT target_id, copy FROM wecan.profile_report_copy(target_id) copy
    WHERE target_type = 1 AND copy IS NOT NULL
    UNION ALL
    SELECT c.requester_id, copy || jsonb_build_object('introduction', c.introduction)
    FROM wecan.connections c CROSS JOIN LATERAL wecan.profile_report_copy(c.requester_id) copy
    WHERE target_type = 2 AND c.id = target_id AND reporter IN (c.low_id, c.high_id) AND reporter <> c.requester_id
      AND copy IS NOT NULL
    UNION ALL
    SELECT m.sender_id, jsonb_build_object('displayName', n.display_name, 'username', u.username, 'text', m.text,
                                           'sentAt', m.sent_at)
    FROM wecan.messages m
    JOIN wecan.conversation_members r ON r.conversation_id = m.conversation_id AND r.user_id = reporter
    JOIN wecan.users u ON u.id = m.sender_id
    JOIN wecan.user_profiles n ON n.user_id = m.sender_id
    WHERE target_type = 3 AND m.id = target_id AND m.sender_id <> reporter
    UNION ALL
    SELECT f.owner_id, copy || jsonb_build_object('photos', jsonb_build_array(f.id))
    FROM wecan.media_files f CROSS JOIN LATERAL wecan.profile_report_copy(f.owner_id) copy
    WHERE target_type = 4 AND f.id = target_id AND f.purpose = 1 AND f.state = 2 AND f.owner_id <> reporter
      AND copy IS NOT NULL
    UNION ALL
    SELECT s.user_id, copy || jsonb_build_object('note', s.note)
    FROM wecan.now_sessions s CROSS JOIN LATERAL wecan.profile_report_copy(s.user_id) copy
    WHERE target_type = 5 AND s.id = target_id AND s.user_id <> reporter AND copy IS NOT NULL
    UNION ALL
    SELECT i.inviter_id, copy || jsonb_build_object('note', i.note)
    FROM wecan.now_invitations i
    JOIN wecan.now_sessions s ON s.id = i.session_id AND s.user_id = reporter
    CROSS JOIN LATERAL wecan.profile_report_copy(i.inviter_id) copy
    WHERE target_type = 6 AND i.id = target_id AND copy IS NOT NULL
    UNION ALL
    SELECT a.host_id, copy || jsonb_build_object('title', a.title, 'description', a.description,
                                                 'details', concat_ws(E'\n', a.meeting_place, a.cost_note))
    FROM wecan.activities a CROSS JOIN LATERAL wecan.profile_report_copy(a.host_id) copy
    WHERE target_type = 7 AND a.id = target_id AND a.host_id <> reporter AND a.published_at IS NOT NULL
      AND copy IS NOT NULL
    UNION ALL
    SELECT o.user_id, copy || jsonb_build_object('title', c.name, 'description', c.description, 'details', c.rules,
                                                 'cover', wecan.shown_cover(c.id))
    FROM wecan.communities c
    JOIN wecan.community_members o ON o.community_id = c.id AND o.role = 4 AND o.user_id <> reporter
    CROSS JOIN LATERAL wecan.profile_report_copy(o.user_id) copy
    WHERE target_type = 8 AND c.id = target_id AND c.opened_at IS NOT NULL AND copy IS NOT NULL
      AND (c.visibility < 3 OR EXISTS (SELECT FROM wecan.community_members m
                                       WHERE m.community_id = c.id AND m.user_id = reporter AND m.state IN (2, 7)))
    UNION ALL
    SELECT p.author_id, jsonb_build_object('displayName', n.display_name, 'username', u.username, 'title', c.name,
                                           'text', p.text, 'sentAt', p.created_at)
    FROM wecan.community_posts p
    JOIN wecan.communities c ON c.id = p.community_id
    JOIN wecan.users u ON u.id = p.author_id
    JOIN wecan.user_profiles n ON n.user_id = p.author_id
    WHERE target_type = 9 AND p.id = target_id AND p.text IS NOT NULL AND p.author_id <> reporter
      AND wecan.reads_community(reporter, p.community_id)
    UNION ALL
    SELECT r.author_id, jsonb_build_object('displayName', n.display_name, 'username', u.username, 'title', c.name,
                                           'text', r.text, 'sentAt', r.created_at)
    FROM wecan.community_replies r
    JOIN wecan.community_posts p ON p.id = r.post_id
    JOIN wecan.communities c ON c.id = p.community_id
    JOIN wecan.users u ON u.id = r.author_id
    JOIN wecan.user_profiles n ON n.user_id = r.author_id
    WHERE target_type = 10 AND r.id = target_id AND r.text IS NOT NULL AND r.author_id <> reporter
      AND wecan.reads_community(reporter, p.community_id)
    UNION ALL
    SELECT e.organizer_id, copy || jsonb_build_object('title', e.title, 'description', e.description, 'details',
               concat_ws(E'\n', e.venue, e.online_link,
                         (SELECT string_agg(n.text, E'\n' ORDER BY n.created_at)
                          FROM (SELECT text, created_at FROM wecan.event_updates WHERE event_id = e.id
                                ORDER BY created_at DESC LIMIT 10) n)),
               'cover', wecan.shown_cover(e.id))
    FROM wecan.events e CROSS JOIN LATERAL wecan.profile_report_copy(e.organizer_id) copy
    WHERE target_type = 11 AND e.id = target_id AND e.organizer_id <> reporter AND e.published_at IS NOT NULL
      AND copy IS NOT NULL
    UNION ALL
    SELECT NULL, jsonb_build_object('title', p.name, 'details', concat_ws(E'\n', p.address, p.opening_hours))
    FROM wecan.places p
    WHERE target_type = 12 AND p.id = target_id AND p.state = 2
$$;

-- As before. Everybody on the team may decide about something that belongs to nobody.
CREATE OR REPLACE FUNCTION wecan.staff_may_handle(member uuid, person uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (
        SELECT FROM wecan.staff_accounts s
        WHERE s.id = member AND s.status = 2
          AND (person IS NULL
               OR s.app_user_id IS DISTINCT FROM person
              AND (s.role = 2
                   OR NOT EXISTS (SELECT FROM wecan.staff_accounts t WHERE t.app_user_id = person AND t.status <> 3)
                  AND NOT EXISTS (SELECT FROM wecan.connections c
                                  WHERE c.status = 2 AND c.low_id = least(s.app_user_id, person)
                                    AND c.high_id = greatest(s.app_user_id, person)))))
$$;

-- kind 5: a place that people reported, whose source differs from a correction, or that the source lost while the team
-- corrected it or somebody saved it. Other lost places only leave the list. The item is the place, so everything about it
-- is decided at once, and its report cases do not stand among those about people.
CREATE INDEX saved_items_place_idx ON wecan.saved_items(item_id) WHERE item_type = 4;
CREATE INDEX place_source_entries_missing_idx ON wecan.place_source_entries(place_id) WHERE missing_since IS NOT NULL;
CREATE OR REPLACE VIEW wecan.staff_queue AS
SELECT 1::smallint AS kind, id AS item_id, target_type, subject_id, is_urgent, opened_at AS waiting_since
FROM wecan.report_cases WHERE closed_at IS NULL AND target_type <> 12
UNION ALL
SELECT 2::smallint, m.id, NULL::smallint, m.owner_id, false, m.uploaded_at
FROM wecan.media_files m JOIN wecan.users u ON u.id = m.owner_id AND u.status = 1
WHERE m.state = 1
UNION ALL
SELECT 3::smallint, k.id, k.target_type, k.owner_id, false, k.sent_at
FROM wecan.content_checks k JOIN wecan.users u ON u.id = k.owner_id AND u.status = 1
WHERE k.decided_at IS NULL
UNION ALL
SELECT 4::smallint, c.id, 8::smallint, c.former_owner_id, false, c.read_only_at
FROM wecan.communities c WHERE c.state = 4
UNION ALL
SELECT 5::smallint, w.place_id, 12::smallint, NULL::uuid, bool_or(w.is_urgent), min(w.since)
FROM (SELECT target_id AS place_id, is_urgent, opened_at AS since
      FROM wecan.report_cases WHERE closed_at IS NULL AND target_type = 12
      UNION ALL
      SELECT place_id, false, news_since FROM wecan.place_corrections WHERE news_since IS NOT NULL
      UNION ALL
      SELECT e.place_id, false, e.missing_since
      FROM wecan.place_source_entries e JOIN wecan.places p ON p.id = e.place_id AND p.state = 3
      WHERE e.missing_since IS NOT NULL
        AND (EXISTS (SELECT FROM wecan.place_corrections c WHERE c.place_id = e.place_id)
             OR EXISTS (SELECT FROM wecan.saved_items s WHERE s.item_type = 4 AND s.item_id = e.place_id))) w
GROUP BY w.place_id;

-- kind 20: staff added a place, 21: changed what it says, 22: listed it, 23: hid it, 24: looked at it and left it as it is.
-- None of them is about a person.
ALTER TABLE wecan.staff_actions
    DROP CONSTRAINT staff_actions_kind_check,
    ADD CONSTRAINT staff_actions_kind_check CHECK (kind BETWEEN 1 AND 24),
    DROP CONSTRAINT staff_actions_decision,
    ADD CONSTRAINT staff_actions_decision CHECK (kind < 6 OR kind IN (14, 15, 17, 20, 21, 22, 24) OR reason IS NOT NULL),
    DROP CONSTRAINT staff_actions_record,
    ADD CONSTRAINT staff_actions_record
        CHECK ((kind BETWEEN 17 AND 24) = (record_id IS NOT NULL) AND (record_id IS NULL) = (record_type IS NULL));

COMMIT;

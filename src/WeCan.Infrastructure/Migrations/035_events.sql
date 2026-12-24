-- Events, their registrations and the updates of their organizers (step D12, part 1; Discovery requirements section 8,
-- decisions C5, C17, C25, C27 and C33). Cover images follow with part 2.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- A gathering that people register for. state: 1 draft, 2 waiting for staff, 3 published, 4 completed, 5 cancelled.
-- visibility: 1 public, 2 the members of one community. venue is for everyone, online_link for registered people only.
-- capacity counts registered people, without the organizer. registration_ends_at: earlier than the start, when the
-- organizer wants that. refusal: what staff wrote when they refused the last check. removed_at: staff took it down after a
-- report. It is then shown to nobody.
CREATE TABLE wecan.events (
    id uuid PRIMARY KEY,
    organizer_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    state smallint NOT NULL DEFAULT 1 CHECK (state BETWEEN 1 AND 5),
    title text NOT NULL CHECK (title ~ '[^[:space:]]' AND length(title) <= 80),
    description text NOT NULL CHECK (description ~ '[^[:space:]]' AND length(description) <= 2000),
    category_code text COLLATE "C" NOT NULL REFERENCES wecan.activity_categories ON DELETE RESTRICT,
    area_code text COLLATE "C" NOT NULL REFERENCES wecan.areas ON DELETE RESTRICT,
    starts_at timestamptz NOT NULL,
    ends_at timestamptz NOT NULL CHECK (ends_at > starts_at AND ends_at <= starts_at + interval '14 days'),
    time_zone text NOT NULL CHECK (length(time_zone) BETWEEN 1 AND 64),
    venue text CHECK (venue ~ '[^[:space:]]' AND length(venue) <= 200),
    online_link text CHECK (online_link ~ '^https://[^[:space:]]+$' AND length(online_link) <= 500),
    capacity smallint NOT NULL CHECK (capacity BETWEEN 1 AND 1000),
    registration_ends_at timestamptz CHECK (registration_ends_at <= starts_at),
    visibility smallint NOT NULL CHECK (visibility BETWEEN 1 AND 2),
    community_id uuid REFERENCES wecan.communities ON DELETE RESTRICT,
    refusal text CHECK (length(refusal) <= 500),
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL CHECK (updated_at >= created_at),
    published_at timestamptz CHECK (published_at >= created_at),
    reminder_at timestamptz,
    closed_at timestamptz CHECK (closed_at >= created_at),
    removed_at timestamptz,
    CHECK (venue IS NOT NULL OR online_link IS NOT NULL),
    CHECK (visibility = 1 OR community_id IS NOT NULL),
    CHECK (state NOT IN (3, 4) OR published_at IS NOT NULL),
    CHECK (state > 2 OR published_at IS NULL),
    CHECK ((state > 3) = (closed_at IS NOT NULL)),
    CHECK (removed_at IS NULL OR state > 3)
);
CREATE INDEX events_organizer_idx ON wecan.events(organizer_id, created_at DESC);
CREATE INDEX events_list_idx ON wecan.events(starts_at, id) WHERE state = 3 AND visibility = 1;
CREATE INDEX events_community_idx ON wecan.events(community_id, starts_at, id)
    WHERE state = 3 AND community_id IS NOT NULL;
CREATE INDEX events_waiting_idx ON wecan.events(starts_at) WHERE state = 2;
CREATE INDEX events_end_idx ON wecan.events(ends_at) WHERE state = 3;
CREATE INDEX events_reminder_idx ON wecan.events(reminder_at) WHERE state = 3 AND reminder_at IS NOT NULL;
CREATE INDEX events_closed_idx ON wecan.events(closed_at) WHERE state > 3;

-- Who comes. state: 1 confirmed, 2 cancelled by the person, 3 removed by the organizer. Only a confirmed one holds a seat.
CREATE TABLE wecan.event_registrations (
    event_id uuid NOT NULL REFERENCES wecan.events ON DELETE CASCADE,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    state smallint NOT NULL CHECK (state BETWEEN 1 AND 3),
    registered_at timestamptz NOT NULL,
    closed_at timestamptz CHECK (closed_at >= registered_at),
    PRIMARY KEY (event_id, user_id),
    CHECK ((state > 1) = (closed_at IS NOT NULL))
);
CREATE INDEX event_registrations_list_idx ON wecan.event_registrations(event_id, registered_at DESC, user_id DESC)
    WHERE state = 1;
CREATE INDEX event_registrations_user_idx ON wecan.event_registrations(user_id, registered_at DESC);

-- What an organizer tells everyone registered. client_id: given by the app, the same for every attempt to send it.
CREATE TABLE wecan.event_updates (
    id uuid PRIMARY KEY,
    event_id uuid NOT NULL REFERENCES wecan.events ON DELETE CASCADE,
    client_id uuid NOT NULL,
    text text NOT NULL CHECK (text ~ '[^[:space:]]' AND length(text) <= 1000),
    created_at timestamptz NOT NULL,
    UNIQUE (event_id, client_id)
);
CREATE INDEX event_updates_list_idx ON wecan.event_updates(event_id, created_at DESC, id DESC);

-- kind 26: staff approved an event, 27: refused it, 28: it started before staff decided, 29: the recipient is registered,
-- 30: the organizer removed them, 31: time, venue or link changed, 32: the organizer wrote an update, 33: cancelled,
-- 34: it is about to start. The subject is always the event.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 34);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 34);

-- When the people who take part are reminded: a day before the start, or two hours before when a day is over already.
-- The application follows the same rule when a time changes.
CREATE FUNCTION wecan.reminder_time(starts_at timestamptz, moment timestamptz)
RETURNS timestamptz
LANGUAGE sql IMMUTABLE
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT CASE WHEN starts_at - moment > interval '1 day' THEN starts_at - interval '1 day'
                WHEN starts_at - moment > interval '2 hours' THEN starts_at - interval '2 hours' END
$$;
REVOKE ALL ON FUNCTION wecan.reminder_time(timestamptz, timestamptz) FROM PUBLIC;

-- Decision C17: the first event of an organizer waits for staff, and so does the next one after staff removed one of
-- theirs. An event that went public after the last removal shows that staff trust them. The function decides this itself, so
-- the role of Events cannot publish around the check. It answers whether the draft went public.
CREATE FUNCTION wecan.publish_event(event uuid, moment timestamptz)
RETURNS boolean
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    WITH opened AS (
        UPDATE wecan.events e
        SET state = 3, published_at = greatest(moment, created_at), refusal = NULL,
            reminder_at = wecan.reminder_time(starts_at, moment)
        WHERE e.id = event AND e.state = 1 AND e.starts_at > moment
          AND EXISTS (SELECT FROM wecan.events o
                      WHERE o.organizer_id = e.organizer_id AND o.published_at IS NOT NULL AND o.removed_at IS NULL
                        AND o.published_at > coalesce((SELECT max(r.removed_at) FROM wecan.events r
                                                       WHERE r.organizer_id = e.organizer_id), '-infinity'))
        RETURNING 1
    )
    SELECT EXISTS (SELECT FROM opened)
$$;
REVOKE ALL ON FUNCTION wecan.publish_event(uuid, timestamptz) FROM PUBLIC;

-- Events are the second kind of content that staff check, with the number they have in wecan.reports.
ALTER TABLE wecan.content_checks DROP CONSTRAINT content_checks_target_type_check;
ALTER TABLE wecan.content_checks ADD CONSTRAINT content_checks_target_type_check CHECK (target_type IN (8, 11));
CREATE OR REPLACE FUNCTION wecan.send_check(kind smallint, target uuid, owner uuid, copy jsonb, moment timestamptz)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    UPDATE wecan.communities SET state = 2, refusal = NULL WHERE kind = 8 AND id = target AND state = 1;
    UPDATE wecan.events SET state = 2, refusal = NULL WHERE kind = 11 AND id = target AND state = 1;
    INSERT INTO wecan.content_checks (id, target_type, target_id, owner_id, content, sent_at)
    VALUES (gen_random_uuid(), kind, target, owner, copy, moment)
$$;

-- As before, now also for events. One whose start has passed is not decided any more and goes back to its organizer.
CREATE OR REPLACE FUNCTION wecan.decide_check(check_id uuid, approved boolean, message text, staff uuid,
                                              moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    item wecan.content_checks;
BEGIN
    SELECT * INTO item FROM wecan.content_checks WHERE id = check_id;
    PERFORM FROM wecan.users WHERE id = item.owner_id AND status = 1 FOR SHARE;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    IF item.target_type = 11 THEN
        PERFORM FROM wecan.events WHERE id = item.target_id AND state = 2 AND starts_at > moment FOR UPDATE;
        IF NOT FOUND THEN
            RETURN false;
        END IF;
    ELSE
        PERFORM FROM wecan.communities WHERE id = item.target_id FOR UPDATE;
    END IF;
    UPDATE wecan.content_checks
    SET decided_at = greatest(moment, sent_at), decided_by = staff, is_approved = approved
    WHERE id = check_id AND decided_at IS NULL;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    IF item.target_type = 11 THEN
        UPDATE wecan.events
        SET state = CASE WHEN approved THEN 3 ELSE 1 END,
            published_at = CASE WHEN approved THEN greatest(moment, created_at) END,
            reminder_at = CASE WHEN approved THEN wecan.reminder_time(starts_at, moment) END,
            refusal = CASE WHEN approved THEN NULL ELSE message END
        WHERE id = item.target_id AND state = 2;
    ELSE
        UPDATE wecan.communities
        SET state = CASE WHEN approved THEN 3 ELSE 1 END,
            opened_at = CASE WHEN approved THEN greatest(moment, created_at) END,
            refusal = CASE WHEN approved THEN NULL ELSE message END
        WHERE id = item.target_id AND state = 2;
    END IF;
    RETURN FOUND;
END $$;

-- An event whose start passes while it waits never goes public. It is a draft again, and its organizer is told.
CREATE FUNCTION wecan.expire_event_check(event uuid, moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    organizer uuid;
BEGIN
    UPDATE wecan.events SET state = 1 WHERE id = event AND state = 2 AND starts_at <= moment
    RETURNING organizer_id INTO organizer;
    IF organizer IS NULL THEN
        RETURN false;
    END IF;
    PERFORM wecan.withdraw_check(11::smallint, event);
    INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
    VALUES (28, organizer, event, false, moment);
    RETURN true;
END $$;
REVOKE ALL ON FUNCTION wecan.expire_event_check(uuid, timestamptz) FROM PUBLIC;

-- Completes (4) or cancels (5) an event, whoever or whatever ends it. A cancellation is told to everyone registered and
-- takes the place of what they heard before.
CREATE FUNCTION wecan.close_event(event uuid, new_state smallint, moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    was wecan.events;
BEGIN
    SELECT * INTO was FROM wecan.events WHERE id = event AND state <= 3 FOR UPDATE;
    IF was.id IS NULL THEN
        RETURN false;
    END IF;
    UPDATE wecan.events SET state = new_state, closed_at = greatest(moment, created_at) WHERE id = event;
    PERFORM wecan.withdraw_check(11::smallint, event);
    IF was.state = 3 AND new_state = 5 THEN
        INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
        SELECT k.kind, r.user_id, event, k.kind <> 33, moment
        FROM wecan.event_registrations r CROSS JOIN unnest(ARRAY[29, 31, 34, 33]::smallint[]) WITH ORDINALITY k(kind, place)
        WHERE r.event_id = event AND r.state = 1
        ORDER BY k.place, r.user_id;
        INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
        VALUES (34, was.organizer_id, event, true, moment);
    END IF;
    RETURN true;
END $$;
REVOKE ALL ON FUNCTION wecan.close_event(uuid, smallint, timestamptz) FROM PUBLIC;

-- An account that stops being active cancels the coming events it organizes (decision C25) and gives back its seats in
-- those of others. A trigger does this, so no way of deactivating, suspending or deleting can forget it. Nothing returns
-- with the account. An event that waits for staff is kept as a draft is, and staff do not see it meanwhile.
CREATE FUNCTION wecan.end_events_with_account()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    plan record;
BEGIN
    PERFORM FROM wecan.users
    WHERE id <> NEW.id AND id IN (
        SELECT r.user_id FROM wecan.event_registrations r JOIN wecan.events e ON e.id = r.event_id
        WHERE e.organizer_id = NEW.id AND e.state = 3 AND r.state = 1)
    ORDER BY id FOR KEY SHARE;
    FOR plan IN
        SELECT e.id, e.organizer_id FROM wecan.events e
        WHERE e.state = 3 AND e.starts_at > statement_timestamp()
          AND (e.organizer_id = NEW.id
               OR EXISTS (SELECT FROM wecan.event_registrations r
                          WHERE r.event_id = e.id AND r.user_id = NEW.id AND r.state = 1))
        ORDER BY e.id FOR UPDATE
    LOOP
        IF plan.organizer_id = NEW.id THEN
            PERFORM wecan.close_event(plan.id, 5::smallint, statement_timestamp());
        ELSE
            UPDATE wecan.event_registrations
            SET state = 2, closed_at = greatest(statement_timestamp(), registered_at)
            WHERE event_id = plan.id AND user_id = NEW.id AND state = 1;
        END IF;
    END LOOP;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.end_events_with_account() FROM PUBLIC;
CREATE TRIGGER end_events_with_account AFTER UPDATE OF status ON wecan.users
    FOR EACH ROW WHEN (OLD.status = 1 AND NEW.status <> 1) EXECUTE FUNCTION wecan.end_events_with_account();

-- Type 11 is an event that was published at some time, with its last updates, for anyone but its organizer. The rest is as
-- before.
ALTER TABLE wecan.reports DROP CONSTRAINT reports_target_type_check;
ALTER TABLE wecan.reports ADD CONSTRAINT reports_target_type_check CHECK (target_type BETWEEN 1 AND 11);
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
    WHERE target_type = 4 AND f.id = target_id AND f.state = 2 AND f.owner_id <> reporter AND copy IS NOT NULL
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
    SELECT o.user_id, copy || jsonb_build_object('title', c.name, 'description', c.description, 'details', c.rules)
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
                                ORDER BY created_at DESC LIMIT 10) n)))
    FROM wecan.events e CROSS JOIN LATERAL wecan.profile_report_copy(e.organizer_id) copy
    WHERE target_type = 11 AND e.id = target_id AND e.organizer_id <> reporter AND e.published_at IS NOT NULL
      AND copy IS NOT NULL
$$;

-- 11: the event is cancelled and shown to nobody. The other kinds are as before.
CREATE OR REPLACE FUNCTION wecan.remove_reported_content(target_type smallint, target_id uuid, removed_at timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    chat uuid;
BEGIN
    CASE target_type
    WHEN 1 THEN
        UPDATE wecan.discovery_profiles
        SET bio = NULL, visible_since = NULL, consent_document_id = NULL, updated_at = greatest(updated_at, removed_at)
        WHERE user_id = target_id;
    WHEN 2 THEN
        UPDATE wecan.connections SET introduction = NULL WHERE id = target_id;
    WHEN 3 THEN
        UPDATE wecan.messages SET sender_id = NULL, text = NULL, client_message_id = NULL WHERE id = target_id
        RETURNING conversation_id INTO chat;
        IF chat IS NOT NULL THEN
            PERFORM wecan.signal_live('conversation', chat, (SELECT array_agg(user_id) FROM wecan.conversation_members
                                                             WHERE conversation_id = chat AND left_at IS NULL));
        END IF;
    WHEN 4 THEN
        PERFORM wecan.remove_photo(target_id, removed_at);
    WHEN 5 THEN
        UPDATE wecan.now_sessions SET note = NULL WHERE id = target_id;
    WHEN 6 THEN
        UPDATE wecan.now_invitations SET note = NULL WHERE id = target_id;
    WHEN 7 THEN
        PERFORM wecan.close_activity(target_id, 4::smallint, removed_at);
        UPDATE wecan.activities SET removed_at = remove_reported_content.removed_at WHERE id = target_id;
    WHEN 8 THEN
        PERFORM wecan.close_community(target_id, removed_at);
        UPDATE wecan.communities SET removed_at = remove_reported_content.removed_at WHERE id = target_id;
    WHEN 9 THEN
        UPDATE wecan.community_posts SET text = NULL, deleted_at = greatest(removed_at, created_at)
        WHERE id = target_id AND text IS NOT NULL;
    WHEN 10 THEN
        UPDATE wecan.community_replies SET text = NULL, deleted_at = greatest(removed_at, created_at)
        WHERE id = target_id AND text IS NOT NULL;
    WHEN 11 THEN
        PERFORM wecan.close_event(target_id, 5::smallint, removed_at);
        UPDATE wecan.events SET removed_at = remove_reported_content.removed_at WHERE id = target_id;
    END CASE;
END $$;

COMMIT;

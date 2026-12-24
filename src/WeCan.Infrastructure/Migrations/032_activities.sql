-- Activities and their group chats (step D9; Discovery requirements section 7, decisions C5, C16, C25, C27 and C33).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- A plan of a host with a small group. state: 1 draft, 2 published, 3 completed, 4 cancelled. "Full" and "in progress"
-- are never stored: they follow from the members and the time.
-- joining: 1 open, 2 the host approves. visibility: 1 public, 2 invite-only. A community joins them with step D11.
-- The meeting place is shown to accepted members, or to everyone when the host wants that (decision C16).
-- removed_at: staff took it down after a report. It is then shown to nobody.
CREATE TABLE wecan.activities (
    id uuid PRIMARY KEY,
    host_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    state smallint NOT NULL DEFAULT 1 CHECK (state BETWEEN 1 AND 4),
    title text NOT NULL CHECK (title ~ '[^[:space:]]' AND length(title) <= 80),
    description text NOT NULL CHECK (description ~ '[^[:space:]]' AND length(description) <= 1000),
    category_code text COLLATE "C" NOT NULL REFERENCES wecan.activity_categories ON DELETE RESTRICT,
    area_code text COLLATE "C" NOT NULL REFERENCES wecan.areas ON DELETE RESTRICT,
    starts_at timestamptz NOT NULL,
    ends_at timestamptz NOT NULL CHECK (ends_at > starts_at AND ends_at <= starts_at + interval '14 days'),
    time_zone text NOT NULL CHECK (length(time_zone) BETWEEN 1 AND 64),
    meeting_place text CHECK (meeting_place ~ '[^[:space:]]' AND length(meeting_place) <= 200),
    place_for_everyone boolean NOT NULL DEFAULT false,
    capacity smallint NOT NULL CHECK (capacity BETWEEN 2 AND 50),
    joining smallint NOT NULL CHECK (joining BETWEEN 1 AND 2),
    visibility smallint NOT NULL CHECK (visibility BETWEEN 1 AND 2),
    cost_note text CHECK (cost_note ~ '[^[:space:]]' AND length(cost_note) <= 140),
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL CHECK (updated_at >= created_at),
    published_at timestamptz CHECK (published_at >= created_at),
    reminder_at timestamptz,
    closed_at timestamptz CHECK (closed_at >= created_at),
    removed_at timestamptz,
    CHECK (state NOT IN (2, 3) OR published_at IS NOT NULL),
    CHECK ((state > 2) = (closed_at IS NOT NULL)),
    CHECK (removed_at IS NULL OR state > 2)
);
CREATE INDEX activities_host_idx ON wecan.activities(host_id, created_at DESC);
CREATE INDEX activities_list_idx ON wecan.activities(starts_at, id) WHERE state = 2 AND visibility = 1;
CREATE INDEX activities_end_idx ON wecan.activities(ends_at) WHERE state = 2;
CREATE INDEX activities_reminder_idx ON wecan.activities(reminder_at) WHERE state = 2 AND reminder_at IS NOT NULL;
CREATE INDEX activities_closed_idx ON wecan.activities(closed_at) WHERE state > 2;

-- Everyone but the host, who always holds one of the seats. state: 1 pending, 2 accepted, 3 declined by the host,
-- 4 withdrawn, 5 removed by the host, 6 invited. Only an accepted member holds a seat.
-- asked_count: how often the person asked, so nobody can ask and withdraw without end.
CREATE TABLE wecan.activity_members (
    activity_id uuid NOT NULL REFERENCES wecan.activities ON DELETE CASCADE,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    state smallint NOT NULL CHECK (state BETWEEN 1 AND 6),
    asked_count smallint NOT NULL DEFAULT 0 CHECK (asked_count >= 0),
    created_at timestamptz NOT NULL,
    invited_at timestamptz,
    joined_at timestamptz,
    closed_at timestamptz CHECK (closed_at >= created_at),
    PRIMARY KEY (activity_id, user_id),
    CHECK (state <> 2 OR joined_at IS NOT NULL),
    CHECK (state <> 6 OR invited_at IS NOT NULL),
    CHECK ((state IN (3, 4, 5)) = (closed_at IS NOT NULL))
);
CREATE INDEX activity_members_user_idx ON wecan.activity_members(user_id, created_at DESC);

-- kind 12: people ask to join the recipient's activity, one notification until nobody waits, 13: the request was
-- accepted, 14: the request was refused or the person removed, 15: time or place changed, 16: cancelled, 17: it is
-- about to start, 18: the recipient is invited. The subject is always the activity.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 18);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 18);

-- Conversation kind 2: the group chat of one activity, with the host and the accepted members. It accepts messages
-- until closes_at. When the activity is deleted with its host's account, the chat stays for the others without a name.
ALTER TABLE wecan.conversations
    DROP CONSTRAINT conversations_kind_check,
    ADD CONSTRAINT conversations_kind_check CHECK (kind BETWEEN 1 AND 2),
    ADD COLUMN activity_id uuid UNIQUE REFERENCES wecan.activities ON DELETE SET NULL,
    ADD COLUMN closes_at timestamptz,
    ADD CONSTRAINT conversations_group_check
        CHECK ((kind = 2) = (closes_at IS NOT NULL) AND (kind = 2 OR activity_id IS NULL));

-- Whether one of two people no longer reads what the other writes in a shared group, after a block either way. It says
-- yes or no, and never who blocked whom.
CREATE FUNCTION wecan.stops_seeing(viewer uuid, author uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (SELECT FROM wecan.blocks
                   WHERE (blocker_id = viewer AND blocked_id = author) OR (blocker_id = author AND blocked_id = viewer))
$$;
REVOKE ALL ON FUNCTION wecan.stops_seeing(uuid, uuid) FROM PUBLIC;

-- Opens the group chat of an activity with its host as the first member.
CREATE FUNCTION wecan.open_group_chat(activity uuid, host uuid, opened_at timestamptz, closing_at timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    chat uuid := gen_random_uuid();
BEGIN
    INSERT INTO wecan.conversations (id, kind, activity_id, closes_at, created_at, last_activity_at)
    VALUES (chat, 2, activity, closing_at, opened_at, opened_at);
    INSERT INTO wecan.conversation_members (conversation_id, user_id, joined_at) VALUES (chat, host, opened_at);
    PERFORM wecan.signal_live('conversation', chat, ARRAY[host]);
END $$;
REVOKE ALL ON FUNCTION wecan.open_group_chat(uuid, uuid, timestamptz, timestamptz) FROM PUBLIC;

-- Lets an accepted member into the group chat. What was written before is there to read and does not count as unread.
CREATE FUNCTION wecan.join_group_chat(activity uuid, member uuid, moment timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    chat wecan.conversations;
BEGIN
    SELECT * INTO chat FROM wecan.conversations WHERE activity_id = activity FOR UPDATE;
    INSERT INTO wecan.conversation_members (conversation_id, user_id, joined_at, last_read_sequence)
    VALUES (chat.id, member, moment, chat.last_sequence)
    ON CONFLICT (conversation_id, user_id)
        DO UPDATE SET left_at = NULL, joined_at = moment, last_read_sequence = chat.last_sequence;
    PERFORM wecan.signal_live('conversation', chat.id, ARRAY[member]);
END $$;
REVOKE ALL ON FUNCTION wecan.join_group_chat(uuid, uuid, timestamptz) FROM PUBLIC;

-- Takes a person who left or was removed out of the group chat, with the notification about it.
CREATE FUNCTION wecan.leave_group_chat(activity uuid, member uuid, moment timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    chat uuid;
BEGIN
    SELECT id INTO chat FROM wecan.conversations WHERE activity_id = activity FOR UPDATE;
    UPDATE wecan.conversation_members SET left_at = greatest(moment, joined_at)
    WHERE conversation_id = chat AND user_id = member AND left_at IS NULL;
    IF FOUND THEN
        INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
        VALUES (3, member, chat, true, moment);
        PERFORM wecan.signal_live('conversation', chat, ARRAY[member]);
    END IF;
END $$;
REVOKE ALL ON FUNCTION wecan.leave_group_chat(uuid, uuid, timestamptz) FROM PUBLIC;

-- Moves the time after which a group chat accepts no more messages.
CREATE FUNCTION wecan.close_group_chat(activity uuid, closing_at timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    chat uuid;
BEGIN
    UPDATE wecan.conversations SET closes_at = closing_at
    WHERE activity_id = activity AND closes_at IS DISTINCT FROM closing_at
    RETURNING id INTO chat;
    IF chat IS NOT NULL THEN
        PERFORM wecan.signal_live('conversation', chat, (SELECT array_agg(user_id) FROM wecan.conversation_members
                                                         WHERE conversation_id = chat AND left_at IS NULL));
    END IF;
END $$;
REVOKE ALL ON FUNCTION wecan.close_group_chat(uuid, timestamptz) FROM PUBLIC;

-- Completes (3) or cancels (4) an activity, whoever or whatever ends it. Waiting requests and invitations are withdrawn
-- with their notifications. A cancellation is told to every member, and the group chat then closes 7 days later.
CREATE FUNCTION wecan.close_activity(activity uuid, new_state smallint, moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    was wecan.activities;
BEGIN
    SELECT * INTO was FROM wecan.activities WHERE id = activity AND state <= 2 FOR UPDATE;
    IF was.id IS NULL THEN
        RETURN false;
    END IF;
    UPDATE wecan.activities SET state = new_state, closed_at = greatest(moment, created_at) WHERE id = activity;
    IF was.state = 1 THEN
        RETURN true;
    END IF;
    WITH waiting AS (
        SELECT user_id, state FROM wecan.activity_members WHERE activity_id = activity AND state IN (1, 6)
    ), withdrawn AS (
        UPDATE wecan.activity_members SET state = 4, closed_at = greatest(moment, created_at)
        WHERE activity_id = activity AND state IN (1, 6)
    )
    INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
    SELECT 18, user_id, activity, true, moment FROM waiting WHERE state = 6
    UNION ALL
    SELECT 12, was.host_id, activity, true, moment WHERE EXISTS (SELECT FROM waiting WHERE state = 1);
    IF new_state = 4 THEN
        INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
        SELECT k.kind, m.user_id, activity, k.kind <> 16, moment
        FROM wecan.activity_members m CROSS JOIN unnest(ARRAY[15, 17, 16]::smallint[]) WITH ORDINALITY k(kind, place)
        WHERE m.activity_id = activity AND m.state = 2
        ORDER BY k.place, m.user_id;
        PERFORM wecan.close_group_chat(activity, least(was.ends_at, moment) + interval '7 days');
    END IF;
    RETURN true;
END $$;
REVOKE ALL ON FUNCTION wecan.close_activity(uuid, smallint, timestamptz) FROM PUBLIC;

-- An account that stops being active cancels the coming activities it hosts (decision C25) and gives back its seats in
-- those of others. A trigger does this, so no way of deactivating, suspending or deleting can forget it. Nothing
-- returns with the account.
CREATE FUNCTION wecan.end_activities_with_account()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    plan record;
BEGIN
    PERFORM FROM wecan.users
    WHERE id <> NEW.id AND id IN (
        SELECT m.user_id FROM wecan.activity_members m JOIN wecan.activities a ON a.id = m.activity_id
        WHERE a.host_id = NEW.id AND a.state = 2 AND m.state IN (1, 2, 6)
        UNION ALL
        SELECT a.host_id FROM wecan.activity_members m JOIN wecan.activities a ON a.id = m.activity_id
        WHERE m.user_id = NEW.id AND a.state = 2 AND m.state IN (1, 2, 6))
    ORDER BY id FOR KEY SHARE;
    FOR plan IN
        SELECT a.id, a.host_id FROM wecan.activities a
        WHERE a.state = 2 AND a.starts_at > statement_timestamp()
          AND (a.host_id = NEW.id
               OR EXISTS (SELECT FROM wecan.activity_members m
                          WHERE m.activity_id = a.id AND m.user_id = NEW.id AND m.state IN (1, 2, 6)))
        ORDER BY a.id FOR UPDATE
    LOOP
        IF plan.host_id = NEW.id THEN
            PERFORM wecan.close_activity(plan.id, 4::smallint, statement_timestamp());
        ELSE
            UPDATE wecan.activity_members SET state = 4, closed_at = greatest(statement_timestamp(), created_at)
            WHERE activity_id = plan.id AND user_id = NEW.id AND state IN (1, 2, 6);
            PERFORM wecan.leave_group_chat(plan.id, NEW.id, statement_timestamp());
            INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
            SELECT 12, plan.host_id, plan.id, true, statement_timestamp()
            WHERE NOT EXISTS (SELECT FROM wecan.activity_members WHERE activity_id = plan.id AND state = 1);
        END IF;
    END LOOP;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.end_activities_with_account() FROM PUBLIC;
CREATE TRIGGER end_activities_with_account AFTER UPDATE OF status ON wecan.users
    FOR EACH ROW WHEN (OLD.status = 1 AND NEW.status <> 1) EXECUTE FUNCTION wecan.end_activities_with_account();

-- A block also takes back requests and invitations between a host and the other person. An accepted member stays in the
-- group, and the host can remove them (requirements section 14).
CREATE OR REPLACE FUNCTION wecan.end_contact(one uuid, other uuid, ended_at timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    chat uuid;
BEGIN
    UPDATE wecan.connections
    SET status = CASE status WHEN 1 THEN 4 ELSE 6 END, closed_at = greatest(ended_at, created_at)
    WHERE low_id = least(one, other) AND high_id = greatest(one, other) AND status <= 2;
    UPDATE wecan.now_sessions s SET status = 3
    WHERE s.status = 2 AND s.user_id IN (one, other)
      AND EXISTS (SELECT FROM wecan.now_invitations i
                  WHERE i.session_id = s.id AND i.status = 2 AND i.inviter_id IN (one, other));
    UPDATE wecan.now_invitations i SET status = 4, closed_at = greatest(ended_at, i.created_at)
    FROM wecan.now_sessions s
    WHERE s.id = i.session_id AND i.status <= 2
      AND ((s.user_id = one AND i.inviter_id = other) OR (s.user_id = other AND i.inviter_id = one));
    SELECT id INTO chat FROM wecan.conversations
    WHERE kind = 1 AND low_id = least(one, other) AND high_id = greatest(one, other) FOR UPDATE;
    IF chat IS NOT NULL THEN
        UPDATE wecan.conversation_links l SET ends_at = ended_at
        WHERE l.conversation_id = chat AND (l.ends_at IS NULL OR l.ends_at > ended_at);
        PERFORM wecan.signal_live('conversation', chat, (SELECT array_agg(user_id) FROM wecan.conversation_members
                                                         WHERE conversation_id = chat AND left_at IS NULL));
    END IF;
    WITH withdrawn AS (
        UPDATE wecan.activity_members m SET state = 4, closed_at = greatest(ended_at, m.created_at)
        FROM wecan.activities a
        WHERE a.id = m.activity_id AND m.state IN (1, 6)
          AND ((a.host_id = one AND m.user_id = other) OR (a.host_id = other AND m.user_id = one))
        RETURNING a.id, a.host_id, m.user_id
    )
    INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
    SELECT 12, w.host_id, w.id, true, ended_at FROM withdrawn w
    WHERE NOT EXISTS (SELECT FROM wecan.activity_members o
                      WHERE o.activity_id = w.id AND o.state = 1 AND o.user_id <> w.user_id);
    -- A shared group chat goes on, but each of the two reads it again without the other's messages.
    PERFORM wecan.signal_live('conversation', c.id, ARRAY[one, other])
    FROM wecan.conversations c
    JOIN wecan.conversation_members x ON x.conversation_id = c.id AND x.user_id = one AND x.left_at IS NULL
    JOIN wecan.conversation_members y ON y.conversation_id = c.id AND y.user_id = other AND y.left_at IS NULL
    WHERE c.kind = 2;
    DELETE FROM wecan.outbox_events
    WHERE (recipient_id = one AND actor_id = other) OR (recipient_id = other AND actor_id = one);
    DELETE FROM wecan.notifications
    WHERE (user_id = one AND actor_id = other) OR (user_id = other AND actor_id = one);
END $$;

-- A group chat is open until its time, for everyone who is in it. A private one is as before.
CREATE OR REPLACE FUNCTION wecan.chat_state(chat uuid, moment timestamptz)
RETURNS TABLE (is_open boolean, closes_at timestamptz)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT CASE c.kind
               WHEN 2 THEN c.closes_at > moment
               ELSE count(l.source_id) > 0
                    AND (SELECT count(*) FROM wecan.conversation_members m
                         WHERE m.conversation_id = c.id AND m.left_at IS NULL) = 2
                    AND wecan.may_interact(c.low_id, c.high_id)
           END,
           CASE WHEN c.kind = 2 THEN c.closes_at WHEN bool_or(l.ends_at IS NULL) THEN NULL ELSE max(l.ends_at) END
    FROM wecan.conversations c
    LEFT JOIN wecan.conversation_links l
      ON l.conversation_id = c.id AND l.started_at <= moment AND (l.ends_at IS NULL OR l.ends_at > moment)
    WHERE c.id = chat
    GROUP BY c.id
$$;

-- Type 7 is an activity that was published at some time, for anyone but its host.
ALTER TABLE wecan.reports DROP CONSTRAINT reports_target_type_check;
ALTER TABLE wecan.reports ADD CONSTRAINT reports_target_type_check CHECK (target_type BETWEEN 1 AND 7);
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
$$;

-- 7: the activity is cancelled and shown to nobody. The other kinds are as before.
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
    END CASE;
END $$;

COMMIT;

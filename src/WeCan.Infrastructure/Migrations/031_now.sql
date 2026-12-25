-- WE CAN NOW (step D8; Discovery requirements section 6, decisions C11, C14 and C15), and the list of categories that
-- Activities will share.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- What people do together. This is the first list, for the owner to review. A code is never reused.
CREATE TABLE wecan.activity_categories (
    code text COLLATE "C" PRIMARY KEY CHECK (code ~ '^[a-z0-9]+(-[a-z0-9]+)*$' AND length(code) <= 60),
    name_en text NOT NULL,
    name_ne text NOT NULL,
    is_active boolean NOT NULL DEFAULT true
);
INSERT INTO wecan.activity_categories (code, name_en, name_ne) VALUES
    ('arts-and-culture', 'Arts and culture', 'कला र संस्कृति'),
    ('board-games', 'Board games', 'बोर्ड गेम'),
    ('coffee-and-tea', 'Coffee and tea', 'कफी र चिया'),
    ('cycling', 'Cycling', 'साइकल'),
    ('food', 'Food', 'खाना'),
    ('hiking-and-trekking', 'Hiking and trekking', 'पदयात्रा'),
    ('language-practice', 'Language practice', 'भाषा अभ्यास'),
    ('movies', 'Movies', 'चलचित्र'),
    ('music', 'Music', 'सङ्गीत'),
    ('sightseeing', 'Sightseeing', 'घुमफिर'),
    ('sports', 'Sports', 'खेलकुद'),
    ('studying', 'Studying', 'पढाइ'),
    ('volunteering', 'Volunteering', 'स्वयंसेवा'),
    ('walking-and-running', 'Walking and running', 'हिँडाइ र दौड'),
    ('other', 'Something else', 'अन्य');

-- One time a person is free. status: 1 active, 2 matched, 3 paused, 4 ended by its publisher, 5 expired. The first three
-- are open, and a person has one open session, whichever phone starts it.
-- audience: 1 people nearby, 2 connections only (decision C14). The area is a city or municipality, never a position.
CREATE TABLE wecan.now_sessions (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    status smallint NOT NULL DEFAULT 1 CHECK (status BETWEEN 1 AND 5),
    intents smallint[] NOT NULL CHECK (cardinality(intents) BETWEEN 1 AND 7
                                       AND intents <@ ARRAY[1, 2, 3, 4, 5, 6, 7]::smallint[]),
    category_code text COLLATE "C" REFERENCES wecan.activity_categories ON DELETE RESTRICT,
    note text CHECK (note ~ '[^[:space:]]' AND length(note) <= 140),
    area_code text COLLATE "C" NOT NULL REFERENCES wecan.areas ON DELETE RESTRICT,
    audience smallint NOT NULL CHECK (audience BETWEEN 1 AND 2),
    starts_at timestamptz NOT NULL,
    ends_at timestamptz NOT NULL CHECK (ends_at > starts_at AND ends_at <= starts_at + interval '2 hours'),
    closed_at timestamptz CHECK (closed_at >= starts_at),
    ending_told_at timestamptz,
    CHECK ((status > 3) = (closed_at IS NOT NULL))
);
CREATE UNIQUE INDEX now_sessions_one_open_key ON wecan.now_sessions(user_id) WHERE status <= 3;
CREATE INDEX now_sessions_user_idx ON wecan.now_sessions(user_id, starts_at DESC);
CREATE INDEX now_sessions_list_idx ON wecan.now_sessions(starts_at DESC, id DESC) WHERE status = 1;
CREATE INDEX now_sessions_end_idx ON wecan.now_sessions(ends_at) WHERE status <= 3;
CREATE INDEX now_sessions_closed_idx ON wecan.now_sessions(closed_at) WHERE status > 3;

-- status: 1 pending, 2 accepted, 3 declined, 4 cancelled, 5 expired, 6 released, when the publisher shows the session
-- again after a match. A visitor invites once in each session, and one invitation is accepted at a time (decision C15).
CREATE TABLE wecan.now_invitations (
    id uuid PRIMARY KEY,
    session_id uuid NOT NULL REFERENCES wecan.now_sessions ON DELETE CASCADE,
    inviter_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    status smallint NOT NULL DEFAULT 1 CHECK (status BETWEEN 1 AND 6),
    note text CHECK (note ~ '[^[:space:]]' AND length(note) <= 140),
    created_at timestamptz NOT NULL,
    accepted_at timestamptz CHECK (accepted_at >= created_at),
    closed_at timestamptz CHECK (closed_at >= created_at),
    UNIQUE (session_id, inviter_id),
    CHECK (status NOT IN (2, 6) OR accepted_at IS NOT NULL),
    CHECK ((status > 2) = (closed_at IS NOT NULL))
);
CREATE UNIQUE INDEX now_invitations_one_accepted_key ON wecan.now_invitations(session_id) WHERE status = 2;
CREATE INDEX now_invitations_inviter_idx ON wecan.now_invitations(inviter_id, created_at DESC);

-- kind 9: a NOW invitation was received, 10: one was accepted, 11: the person's own session is about to end.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 11);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 11);

-- Keeps another account from being changed or removed until the transaction ends. An action that tells that person
-- something takes it before the lock on a session, because a change of an account closes its sessions in that order.
CREATE FUNCTION wecan.hold_account(account uuid)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT FROM wecan.users WHERE id = account FOR KEY SHARE
$$;
REVOKE ALL ON FUNCTION wecan.hold_account(uuid) FROM PUBLIC;

-- Whether a person appears to others, for an action that needs it. The profile stays share-locked, so it cannot be
-- hidden between the check and the write.
CREATE FUNCTION wecan.lock_visibility(account uuid)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    shown boolean;
BEGIN
    SELECT visible_since IS NOT NULL INTO shown FROM wecan.discovery_profiles WHERE user_id = account FOR SHARE;
    RETURN coalesce(shown, false);
END $$;
REVOKE ALL ON FUNCTION wecan.lock_visibility(uuid) FROM PUBLIC;

-- Closes an open session, whoever or whatever ends it: its publisher (4) or the time (5). Waiting invitations expire, the
-- notifications about both are taken back, and the chats it opened stop 24 hours after the end (decision C11).
CREATE FUNCTION wecan.close_now_session(session uuid, new_status smallint, moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    closed wecan.now_sessions;
BEGIN
    UPDATE wecan.now_sessions
    SET status = new_status, closed_at = least(greatest(moment, starts_at), ends_at)
    WHERE id = session AND status <= 3
    RETURNING * INTO closed;
    IF closed.id IS NULL THEN
        RETURN false;
    END IF;
    WITH expired AS (
        UPDATE wecan.now_invitations SET status = 5, closed_at = greatest(closed.closed_at, created_at)
        WHERE session_id = session AND status = 1
        RETURNING id
    )
    INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
    SELECT 9, closed.user_id, id, true, closed.closed_at FROM expired;
    IF closed.ending_told_at IS NOT NULL THEN
        INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
        VALUES (11, closed.user_id, session, true, closed.closed_at);
    END IF;
    IF closed.closed_at < closed.ends_at THEN
        PERFORM wecan.end_chat_link(2::smallint, id, closed.closed_at + interval '24 hours')
        FROM wecan.now_invitations WHERE session_id = session AND accepted_at IS NOT NULL ORDER BY id;
    END IF;
    RETURN true;
END $$;
REVOKE ALL ON FUNCTION wecan.close_now_session(uuid, smallint, timestamptz) FROM PUBLIC;

-- Hiding a profile ends the person's session. An account that stops being active also takes back the invitations it
-- sent. Triggers do this, so no way of hiding, deactivating, suspending or deleting can forget to.
CREATE FUNCTION wecan.end_now_when_hidden()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    PERFORM wecan.close_now_session(id, 4::smallint, statement_timestamp())
    FROM wecan.now_sessions WHERE user_id = NEW.user_id AND status <= 3;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.end_now_when_hidden() FROM PUBLIC;
CREATE TRIGGER end_now_when_hidden AFTER UPDATE OF visible_since ON wecan.discovery_profiles
    FOR EACH ROW WHEN (OLD.visible_since IS NOT NULL AND NEW.visible_since IS NULL)
    EXECUTE FUNCTION wecan.end_now_when_hidden();

CREATE FUNCTION wecan.end_now_with_account()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    PERFORM wecan.close_now_session(id, 4::smallint, statement_timestamp())
    FROM wecan.now_sessions WHERE user_id = NEW.id AND status <= 3;
    PERFORM FROM wecan.users
    WHERE id IN (SELECT s.user_id FROM wecan.now_invitations i JOIN wecan.now_sessions s ON s.id = i.session_id
                 WHERE i.inviter_id = NEW.id AND i.status = 1)
    ORDER BY id FOR KEY SHARE;
    WITH cancelled AS (
        UPDATE wecan.now_invitations SET status = 4, closed_at = greatest(statement_timestamp(), created_at)
        WHERE inviter_id = NEW.id AND status = 1
        RETURNING id, session_id
    )
    INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
    SELECT 9, s.user_id, c.id, true, statement_timestamp()
    FROM cancelled c JOIN wecan.now_sessions s ON s.id = c.session_id;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.end_now_with_account() FROM PUBLIC;
CREATE TRIGGER end_now_with_account AFTER UPDATE OF status ON wecan.users
    FOR EACH ROW WHEN (OLD.status = 1 AND NEW.status <> 1) EXECUTE FUNCTION wecan.end_now_with_account();

-- A block takes back the invitations between the two people. A session that was matched with the other person is paused,
-- so it never reappears without its publisher's wish.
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
    DELETE FROM wecan.outbox_events
    WHERE (recipient_id = one AND actor_id = other) OR (recipient_id = other AND actor_id = one);
    DELETE FROM wecan.notifications
    WHERE (user_id = one AND actor_id = other) OR (user_id = other AND actor_id = one);
END $$;

-- Type 5 is a WE CAN NOW session, for anyone else. Type 6 is an invitation, for the publisher who received it. Both keep
-- the note, also after the session ended.
ALTER TABLE wecan.reports DROP CONSTRAINT reports_target_type_check;
ALTER TABLE wecan.reports ADD CONSTRAINT reports_target_type_check CHECK (target_type BETWEEN 1 AND 6);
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
$$;

-- 5 and 6: the note is removed. The other kinds are as before.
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
    END CASE;
END $$;

COMMIT;

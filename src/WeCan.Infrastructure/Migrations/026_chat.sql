-- Text chat (step D4, Discovery requirements section 12) and the signals of the live connection.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- kind: 1 private, for exactly two people however they met (decision C10). An activity's group chat comes with D9.
-- last_sequence numbers the messages of one chat without gaps. Its row is locked for every change to the chat, so a
-- message, a block and a leaving member take turns.
CREATE TABLE wecan.conversations (
    id uuid PRIMARY KEY,
    kind smallint NOT NULL CHECK (kind = 1),
    low_id uuid REFERENCES wecan.users ON DELETE CASCADE,
    high_id uuid REFERENCES wecan.users ON DELETE CASCADE,
    last_sequence bigint NOT NULL DEFAULT 0 CHECK (last_sequence >= 0),
    created_at timestamptz NOT NULL,
    last_activity_at timestamptz NOT NULL CHECK (last_activity_at >= created_at),
    CHECK ((kind = 1) = (low_id IS NOT NULL AND high_id IS NOT NULL)),
    CHECK (low_id < high_id)
);
CREATE UNIQUE INDEX conversations_one_per_pair_key ON wecan.conversations(low_id, high_id) WHERE kind = 1;

-- Why two people may write to each other. The chat accepts messages while any link has not ended.
-- kind: 1 connection, 2 WE CAN NOW invitation, 3 application. source_id is the record of that feature.
CREATE TABLE wecan.conversation_links (
    kind smallint NOT NULL CHECK (kind BETWEEN 1 AND 3),
    source_id uuid NOT NULL,
    conversation_id uuid NOT NULL REFERENCES wecan.conversations ON DELETE CASCADE,
    started_at timestamptz NOT NULL,
    ends_at timestamptz,
    PRIMARY KEY (kind, source_id)
);
CREATE INDEX conversation_links_conversation_idx ON wecan.conversation_links(conversation_id);

CREATE TABLE wecan.conversation_members (
    conversation_id uuid NOT NULL REFERENCES wecan.conversations ON DELETE CASCADE,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    joined_at timestamptz NOT NULL,
    left_at timestamptz,
    last_read_sequence bigint NOT NULL DEFAULT 0 CHECK (last_read_sequence >= 0),
    PRIMARY KEY (conversation_id, user_id)
);
CREATE INDEX conversation_members_user_idx ON wecan.conversation_members(user_id) WHERE left_at IS NULL;

-- When a sender's account is deleted, the row stays without its text and author, so the order and the unread counts of
-- the other person keep working (decision C27).
CREATE TABLE wecan.messages (
    id uuid PRIMARY KEY,
    conversation_id uuid NOT NULL REFERENCES wecan.conversations ON DELETE CASCADE,
    sequence bigint NOT NULL CHECK (sequence > 0),
    sender_id uuid REFERENCES wecan.users ON DELETE RESTRICT,
    client_message_id uuid,
    text text CHECK (text ~ '[^[:space:]]' AND length(text) <= 2000),
    sent_at timestamptz NOT NULL,
    UNIQUE (conversation_id, sequence),
    UNIQUE (conversation_id, sender_id, client_message_id),
    CHECK ((sender_id IS NULL) = (text IS NULL))
);
CREATE INDEX messages_sender_idx ON wecan.messages(sender_id, sent_at DESC);

-- kind 3: new messages in a chat, one notification per chat until it is read.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 3);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 3);

-- Tells every API server that something changed for some people, when the caller's transaction commits. It carries
-- identifiers only, never a text, and nothing is kept: a phone that misses it reads the change when it reconnects.
-- A payload is limited to 8000 bytes, so many people are told in parts.
CREATE FUNCTION wecan.signal_live(kind text, subject uuid, people uuid[])
RETURNS void
LANGUAGE sql VOLATILE
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT pg_notify('wecan_live', jsonb_build_object('kind', kind, 'subject', subject, 'people', part.people)::text)
    FROM (SELECT jsonb_agg(p.id) AS people FROM unnest(people) WITH ORDINALITY p(id, place)
          GROUP BY (p.place - 1) / 100) part
$$;
REVOKE ALL ON FUNCTION wecan.signal_live(text, uuid, uuid[]) FROM PUBLIC;

-- Opens the one chat of two people for a new reason, or continues the chat they already have. The caller holds
-- lock_pair and has checked that both agreed.
CREATE FUNCTION wecan.open_private_chat(one uuid, other uuid, link_kind smallint, source uuid, opened_at timestamptz,
                                        closes_at timestamptz)
RETURNS uuid
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    chat uuid;
BEGIN
    INSERT INTO wecan.conversations AS c (id, kind, low_id, high_id, created_at, last_activity_at)
    VALUES (gen_random_uuid(), 1, least(one, other), greatest(one, other), opened_at, opened_at)
    ON CONFLICT (low_id, high_id) WHERE kind = 1
        DO UPDATE SET last_activity_at = greatest(c.last_activity_at, opened_at)
    RETURNING id INTO chat;
    INSERT INTO wecan.conversation_members (conversation_id, user_id, joined_at)
    VALUES (chat, one, opened_at), (chat, other, opened_at)
    ON CONFLICT (conversation_id, user_id) DO UPDATE SET left_at = NULL;
    INSERT INTO wecan.conversation_links (kind, source_id, conversation_id, started_at, ends_at)
    VALUES (link_kind, source, chat, opened_at, closes_at)
    ON CONFLICT (kind, source_id) DO NOTHING;
    PERFORM wecan.signal_live('conversation', chat, ARRAY[one, other]);
    RETURN chat;
END $$;
REVOKE ALL ON FUNCTION wecan.open_private_chat(uuid, uuid, smallint, uuid, timestamptz, timestamptz) FROM PUBLIC;

-- Ends one reason for a chat, at the given time or earlier. The chat closes when no reason is left.
CREATE FUNCTION wecan.end_chat_link(link_kind smallint, source uuid, closes_at timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    chat uuid;
BEGIN
    SELECT conversation_id INTO chat FROM wecan.conversation_links WHERE kind = link_kind AND source_id = source;
    IF chat IS NOT NULL THEN
        PERFORM FROM wecan.conversations WHERE id = chat FOR UPDATE;
        UPDATE wecan.conversation_links SET ends_at = closes_at
        WHERE kind = link_kind AND source_id = source AND (ends_at IS NULL OR ends_at > closes_at);
        PERFORM wecan.signal_live('conversation', chat, (SELECT array_agg(user_id) FROM wecan.conversation_members
                                                         WHERE conversation_id = chat AND left_at IS NULL));
    END IF;
END $$;
REVOKE ALL ON FUNCTION wecan.end_chat_link(smallint, uuid, timestamptz) FROM PUBLIC;

-- A block closes the chat as well. What was written stays readable for both, and can be reported.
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

-- Whether a chat accepts new messages at a moment, and when it will stop if every reason for it ends. Both people are
-- in it, one reason still holds, and they may deal with each other.
CREATE FUNCTION wecan.chat_state(chat uuid, moment timestamptz)
RETURNS TABLE (is_open boolean, closes_at timestamptz)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT count(l.source_id) > 0
           AND (SELECT count(*) FROM wecan.conversation_members m
                WHERE m.conversation_id = c.id AND m.left_at IS NULL) = 2
           AND wecan.may_interact(c.low_id, c.high_id),
           CASE WHEN bool_or(l.ends_at IS NULL) THEN NULL ELSE max(l.ends_at) END
    FROM wecan.conversations c
    LEFT JOIN wecan.conversation_links l
      ON l.conversation_id = c.id AND l.started_at <= moment AND (l.ends_at IS NULL OR l.ends_at > moment)
    WHERE c.id = chat
    GROUP BY c.id
$$;
REVOKE ALL ON FUNCTION wecan.chat_state(uuid, timestamptz) FROM PUBLIC;

-- Type 3 is a message, for another member of its chat, also after the chat closed.
ALTER TABLE wecan.reports DROP CONSTRAINT reports_target_type_check;
ALTER TABLE wecan.reports ADD CONSTRAINT reports_target_type_check CHECK (target_type BETWEEN 1 AND 3);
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
$$;

-- Connections accepted before this step get their chat.
SELECT wecan.open_private_chat(low_id, high_id, 1::smallint, id, accepted_at, NULL)
FROM wecan.connections WHERE status = 2;
COMMIT;

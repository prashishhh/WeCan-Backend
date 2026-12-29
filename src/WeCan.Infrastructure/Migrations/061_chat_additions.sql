-- Deleting an own message, silencing a chat and seeing who is typing (decision C55).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- A message that its sender deleted keeps its place, its sender and its time, and loses its text for good.
ALTER TABLE wecan.messages
    ADD COLUMN deleted_at timestamptz,
    DROP CONSTRAINT messages_check,
    ADD CONSTRAINT messages_check
        CHECK (CASE WHEN deleted_at IS NULL THEN (sender_id IS NULL) = (text IS NULL) ELSE text IS NULL END),
    ADD CONSTRAINT messages_deleted_at_check CHECK (deleted_at >= sent_at);
-- The unread count of a private chat is a subtraction, from which the deleted messages are taken.
CREATE INDEX messages_deleted_idx ON wecan.messages(conversation_id, sequence) WHERE deleted_at IS NOT NULL;

-- Empties one message of one person. The role of the chats calls it and still cannot change any text itself. The app
-- hears which message it was, except somebody in a group who does not read the sender. Returns whether it was there.
CREATE FUNCTION wecan.delete_own_message(sender uuid, chat uuid, message uuid, moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    UPDATE wecan.messages SET text = NULL, deleted_at = greatest(moment, sent_at)
    WHERE id = message AND conversation_id = chat AND sender_id = sender AND deleted_at IS NULL;
    IF FOUND THEN
        PERFORM wecan.signal_live('message', message, array_agg(m.user_id))
        FROM wecan.conversation_members m JOIN wecan.conversations c ON c.id = m.conversation_id
        WHERE c.id = chat AND m.left_at IS NULL AND (c.kind = 1 OR NOT wecan.stops_seeing(m.user_id, sender));
    END IF;
    RETURN FOUND;
END $$;
REVOKE ALL ON FUNCTION wecan.delete_own_message(uuid, uuid, uuid, timestamptz) FROM PUBLIC;

-- Whether a member wants no alerts on the phone about this chat. Only that person is ever told.
ALTER TABLE wecan.conversation_members ADD COLUMN is_muted boolean NOT NULL DEFAULT false;

-- For the role that sends the alerts, which reads no chat and learns only this.
CREATE FUNCTION wecan.has_muted_chat(person uuid, chat uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (SELECT FROM wecan.conversation_members
                   WHERE conversation_id = chat AND user_id = person AND is_muted)
$$;
REVOKE ALL ON FUNCTION wecan.has_muted_chat(uuid, uuid) FROM PUBLIC;

-- Tells every API server that somebody is typing. It is the one signal that carries a name, and nothing is stored. A
-- payload is limited to 8000 bytes, so many people are told in parts, as in signal_live.
CREATE FUNCTION wecan.signal_typing(chat uuid, person uuid, person_name text, people uuid[])
RETURNS void
LANGUAGE sql VOLATILE
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT pg_notify('wecan_live', jsonb_build_object('kind', 'typing', 'subject', chat, 'people', part.people,
                                                      'person', person, 'name', person_name)::text)
    FROM (SELECT jsonb_agg(p.id) AS people FROM unnest(people) WITH ORDINALITY p(id, place)
          GROUP BY (p.place - 1) / 100) part
$$;
REVOKE ALL ON FUNCTION wecan.signal_typing(uuid, uuid, text, uuid[]) FROM PUBLIC;

-- A message without a text cannot be reported, because there is nothing left to keep. A report made before keeps its
-- copy. The rest is as before.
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
    WHERE target_type = 3 AND m.id = target_id AND m.sender_id <> reporter AND m.text IS NOT NULL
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
    UNION ALL
    SELECT o.publisher_id, copy || jsonb_build_object('title', o.title, 'description', o.description)
    FROM wecan.opportunities o CROSS JOIN LATERAL wecan.profile_report_copy(o.publisher_id) copy
    WHERE target_type = 13 AND o.id = target_id AND o.publisher_id <> reporter AND o.published_at IS NOT NULL
      AND copy IS NOT NULL
    UNION ALL
    SELECT p.applicant_id, copy || jsonb_build_object('title', p.title, 'introduction', p.introduction)
    FROM wecan.opportunity_applications p
    JOIN wecan.opportunities o ON o.id = p.opportunity_id AND o.publisher_id = reporter
    CROSS JOIN LATERAL wecan.profile_report_copy(p.applicant_id) copy
    WHERE target_type = 14 AND p.id = target_id AND copy IS NOT NULL
$$;

COMMIT;

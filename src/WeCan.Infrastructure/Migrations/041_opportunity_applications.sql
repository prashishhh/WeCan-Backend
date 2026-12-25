-- Discovery step D14, part 2: applications to listings, and the private chat that an accepted one opens. This migration
-- only adds, so an older API version keeps working beside it.
BEGIN;

-- One row for each person and listing, whatever became of it (decision C33). A person who withdrew uses it again.
--
-- The title is a copy from the day of the application, so the applicant recognizes a listing that has closed since, and
-- never reads a changed text that staff did not check. Staff can remove the introduction, and the application stays.
CREATE TABLE wecan.opportunity_applications (
    id uuid PRIMARY KEY,
    opportunity_id uuid NOT NULL REFERENCES wecan.opportunities ON DELETE CASCADE,
    applicant_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    -- 1: waits for the publisher, 2: accepted, 3: declined, 4: withdrawn
    state smallint NOT NULL DEFAULT 1 CHECK (state BETWEEN 1 AND 4),
    title text NOT NULL CHECK (length(title) <= 80),
    introduction text CHECK (introduction ~ '[^[:space:]]' AND length(introduction) <= 200),
    asked_count smallint NOT NULL DEFAULT 1 CHECK (asked_count BETWEEN 1 AND 3),
    applied_at timestamptz NOT NULL,
    closed_at timestamptz CHECK (closed_at >= applied_at),
    UNIQUE (opportunity_id, applicant_id),
    CHECK ((state = 1) = (closed_at IS NULL))
);
CREATE INDEX opportunity_applications_list_idx
    ON wecan.opportunity_applications(opportunity_id, state, applied_at DESC, id DESC);
CREATE INDEX opportunity_applications_applicant_idx ON wecan.opportunity_applications(applicant_id, applied_at DESC);

-- kind 45: somebody applied, told to the publisher. 46: accepted, 47: declined, told to the applicant. The subject is
-- always the listing.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 47);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 47);

-- Withdraws the waiting applications to a listing, or only that of one person. The publisher's notification goes when
-- nobody waits any more. The lock on the listing lets applying and withdrawing take turns, so no notification is lost.
CREATE FUNCTION wecan.withdraw_applications(listing uuid, applicant uuid, moment timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    publisher uuid;
BEGIN
    SELECT publisher_id INTO publisher FROM wecan.opportunities WHERE id = listing FOR UPDATE;
    UPDATE wecan.opportunity_applications SET state = 4, closed_at = greatest(moment, applied_at)
    WHERE opportunity_id = listing AND state = 1 AND (applicant IS NULL OR applicant_id = applicant);
    IF FOUND AND NOT EXISTS (SELECT FROM wecan.opportunity_applications
                             WHERE opportunity_id = listing AND state = 1) THEN
        INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
        VALUES (45, publisher, listing, true, moment);
    END IF;
END $$;
REVOKE ALL ON FUNCTION wecan.withdraw_applications(uuid, uuid, timestamptz) FROM PUBLIC;

-- An account that stops being active withdraws the applications it sent, and those it has not answered are over as well
-- (decision C25). Accepted ones stay, because the chat of the two people does.
CREATE FUNCTION wecan.end_applications_with_account()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    PERFORM wecan.withdraw_applications(w.opportunity_id, w.applicant_id, statement_timestamp())
    FROM (SELECT p.opportunity_id, p.applicant_id
          FROM wecan.opportunity_applications p JOIN wecan.opportunities o ON o.id = p.opportunity_id
          WHERE p.state = 1 AND (p.applicant_id = NEW.id OR o.publisher_id = NEW.id)
          ORDER BY p.opportunity_id) w;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.end_applications_with_account() FROM PUBLIC;
CREATE TRIGGER end_applications_with_account AFTER UPDATE OF status ON wecan.users
    FOR EACH ROW WHEN (OLD.status = 1 AND NEW.status <> 1) EXECUTE FUNCTION wecan.end_applications_with_account();

-- A block also withdraws the applications of the one to the listings of the other. The rest is as before.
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
    UPDATE wecan.community_members SET state = 4, invited_by = NULL, closed_at = greatest(ended_at, created_at)
    WHERE state = 7 AND ((user_id = one AND invited_by = other) OR (user_id = other AND invited_by = one));
    PERFORM wecan.withdraw_applications(w.opportunity_id, w.applicant_id, ended_at)
    FROM (SELECT p.opportunity_id, p.applicant_id
          FROM wecan.opportunity_applications p JOIN wecan.opportunities o ON o.id = p.opportunity_id
          WHERE p.state = 1 AND ((o.publisher_id = one AND p.applicant_id = other)
                                 OR (o.publisher_id = other AND p.applicant_id = one))
          ORDER BY p.opportunity_id) w;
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

-- Type 14 is an application, for the publisher who received it. The rest is as before.
ALTER TABLE wecan.reports DROP CONSTRAINT reports_target_type_check;
ALTER TABLE wecan.reports ADD CONSTRAINT reports_target_type_check CHECK (target_type BETWEEN 1 AND 14);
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

-- 13: the waiting applications to the listing are over as well. 14: the introduction is gone. The rest is as before.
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
    WHEN 13 THEN
        PERFORM wecan.close_opportunity(target_id, 4::smallint, removed_at);
        UPDATE wecan.opportunities SET removed_at = remove_reported_content.removed_at WHERE id = target_id;
        PERFORM wecan.withdraw_applications(target_id, NULL, removed_at);
    WHEN 14 THEN
        UPDATE wecan.opportunity_applications SET introduction = NULL WHERE id = target_id;
    END CASE;
END $$;

COMMIT;

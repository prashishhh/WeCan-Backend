-- Cover images of events and communities (step D12, part 2; Discovery requirements sections 9, 10 and 14, decision C7).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- purpose: 1 profile photo, 2 cover of an event, 3 cover of a community. A cover names its event or community in
-- subject_id, which has no reference because it means either. owner_id is who uploaded it, and it goes with their account.
-- A cover has no place among photos, never replaces one by name and says nothing about a face. The rules of profile
-- photos stay as they were.
ALTER TABLE wecan.media_files
    ADD COLUMN subject_id uuid,
    DROP CONSTRAINT media_files_purpose_check,
    ADD CONSTRAINT media_files_purpose_check CHECK (purpose BETWEEN 1 AND 3),
    DROP CONSTRAINT media_files_check3,
    ADD CONSTRAINT media_files_approved_place CHECK (purpose > 1 OR state <> 2 OR position IS NOT NULL),
    DROP CONSTRAINT media_files_check4,
    ADD CONSTRAINT media_files_waiting_place
        CHECK (purpose > 1 OR state <> 1 OR (position IS NULL) = (replaces_id IS NOT NULL)),
    ADD CONSTRAINT media_files_cover CHECK ((purpose > 1) = (subject_id IS NOT NULL)
        AND (purpose = 1 OR (position IS NULL AND replaces_id IS NULL AND NOT shows_face)));
-- One cover is shown, and beside it at most one waits or was refused.
CREATE UNIQUE INDEX media_files_shown_cover_key ON wecan.media_files(subject_id) WHERE purpose > 1 AND state = 2;
CREATE UNIQUE INDEX media_files_new_cover_key ON wecan.media_files(subject_id) WHERE purpose > 1 AND state IN (1, 3);

-- What the features show: everybody the approved cover, and those who may change it also the other one.
CREATE VIEW wecan.covers AS
SELECT subject_id, state, storage_key, refusal FROM wecan.media_files WHERE purpose > 1 AND state IN (1, 2, 3);

-- The cover that others see, or null.
CREATE FUNCTION wecan.shown_cover(subject uuid)
RETURNS uuid
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT id FROM wecan.media_files WHERE subject_id = subject AND purpose > 1 AND state = 2
$$;
REVOKE ALL ON FUNCTION wecan.shown_cover(uuid) FROM PUBLIC;

-- What a cover belongs to, for the member of the team who checks it. No row for a profile photo.
CREATE FUNCTION wecan.cover_subject(photo uuid)
RETURNS TABLE (id uuid, title text)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT e.id, e.title FROM wecan.media_files m JOIN wecan.events e ON e.id = m.subject_id
    WHERE m.id = photo AND m.purpose = 2
    UNION ALL
    SELECT c.id, c.name FROM wecan.media_files m JOIN wecan.communities c ON c.id = m.subject_id
    WHERE m.id = photo AND m.purpose = 3
$$;
REVOKE ALL ON FUNCTION wecan.cover_subject(uuid) FROM PUBLIC;

-- Locks an event (purpose 2) or a community (3) and says how an account stands to it: whether it sees it, whether it may
-- change the cover, which the organizer, or the owner and the admins may, and whether it is still open. No row when there
-- is none or staff removed it. The lock lets a change of the cover and the end of the event or community take turns.
CREATE FUNCTION wecan.lock_cover_subject(account uuid, purpose smallint, subject uuid, moment timestamptz)
RETURNS TABLE (is_seen boolean, may_change boolean, is_open boolean)
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    IF purpose = 2 THEN
        PERFORM FROM wecan.events e WHERE e.id = subject FOR UPDATE;
        RETURN QUERY SELECT e.organizer_id = account, e.organizer_id = account,
            e.state <= 3 AND e.ends_at > moment
        FROM wecan.events e WHERE e.id = subject AND e.removed_at IS NULL;
    ELSIF purpose = 3 THEN
        PERFORM FROM wecan.communities c WHERE c.id = subject FOR UPDATE;
        RETURN QUERY SELECT coalesce(wecan.sees_community(account, c.id), false),
            EXISTS (SELECT FROM wecan.community_members m
                    WHERE m.community_id = c.id AND m.user_id = account AND m.state = 2 AND m.role >= 3), c.state <= 3
        FROM wecan.communities c WHERE c.id = subject AND c.removed_at IS NULL;
    END IF;
END $$;
REVOKE ALL ON FUNCTION wecan.lock_cover_subject(uuid, smallint, uuid, timestamptz) FROM PUBLIC;

-- Takes a photo away as before. Changes of one cover take turns whoever uploaded it, so the lock of a cover is that of its
-- event or community.
CREATE OR REPLACE FUNCTION wecan.remove_photo(photo uuid, at timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    turn uuid;
    place smallint;
BEGIN
    SELECT coalesce(subject_id, owner_id) INTO turn FROM wecan.media_files WHERE id = photo;
    IF turn IS NULL THEN
        RETURN false;
    END IF;
    PERFORM wecan.lock_photos(turn);
    SELECT position INTO place FROM wecan.media_files WHERE id = photo AND state <> 4;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    IF place IS NOT NULL THEN
        UPDATE wecan.media_files SET position = place, replaces_id = NULL WHERE replaces_id = photo AND state = 1;
    END IF;
    UPDATE wecan.media_files
    SET state = 4, position = NULL, refusal = NULL, removed_at = greatest(at, uploaded_at)
    WHERE id = photo;
    RETURN true;
END $$;

-- An event or community that is over keeps the cover that people saw, and staff do not check another one for it. One that
-- staff removed or that is deleted loses every cover.
CREATE FUNCTION wecan.end_covers()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    every_cover boolean := TG_OP = 'DELETE';
BEGIN
    IF TG_OP = 'UPDATE' THEN
        every_cover := NEW.removed_at IS NOT NULL;
    END IF;
    PERFORM wecan.remove_photo(id, statement_timestamp()) FROM wecan.media_files
    WHERE subject_id = OLD.id AND state <> 4 AND (every_cover OR state = 1);
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.end_covers() FROM PUBLIC;
CREATE TRIGGER end_covers AFTER DELETE ON wecan.events
    FOR EACH ROW EXECUTE FUNCTION wecan.end_covers();
CREATE TRIGGER end_covers_when_over AFTER UPDATE OF state, removed_at ON wecan.events
    FOR EACH ROW WHEN (NEW.state > 3) EXECUTE FUNCTION wecan.end_covers();
CREATE TRIGGER end_covers AFTER DELETE ON wecan.communities
    FOR EACH ROW EXECUTE FUNCTION wecan.end_covers();
CREATE TRIGGER end_covers_when_over AFTER UPDATE OF state, removed_at ON wecan.communities
    FOR EACH ROW WHEN (NEW.state = 5) EXECUTE FUNCTION wecan.end_covers();

-- A report about an event or a community names the cover that was shown, and keeps it like the photos of a profile. Its
-- uploader can be somebody else than the person the report is about.
CREATE INDEX reports_cover_idx ON wecan.reports((content_copy->>'cover')) WHERE content_copy->>'cover' IS NOT NULL;
CREATE OR REPLACE FUNCTION wecan.is_reported_photo(photo uuid, person uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (SELECT FROM wecan.reports r WHERE r.subject_id = person AND r.content_copy->'photos' ? photo::text)
        OR EXISTS (SELECT FROM wecan.reports r WHERE r.content_copy->>'cover' = photo::text)
$$;

-- The rest is as before. Type 4 stays for the photos of a profile: a cover is reported with its event or community.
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
    WHERE target_type = 4 AND f.id = target_id AND f.purpose = 1 AND f.state = 2 AND f.owner_id <> reporter AND copy IS NOT NULL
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
$$;

-- kind 35: the cover of an event was approved, 36: refused, 37 and 38: the same for a community. The subject is the event
-- or community.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 38);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 38);

COMMIT;

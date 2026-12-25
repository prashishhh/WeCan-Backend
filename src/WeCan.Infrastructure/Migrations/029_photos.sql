-- Profile photos and their check by staff (step D6; Discovery requirements sections 4 and 14, decisions C6, C7, C34,
-- C35 and C38).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- One picture. The files themselves are in the photo storage, under a random key that says nothing about the owner.
-- purpose: 1 profile photo. Covers of events and communities join with their steps.
-- state: 1 waiting for its check, 2 approved, 3 refused, 4 removed. Only an approved picture is shown to others.
-- position orders a person's photos and limits them to four. A refused or removed one has none, and so does one that
-- waits to replace another. shows_face is what the check found: the main photo has to show the person's own face.
-- decided_by is empty for a waiting picture, and would be for one decided by an automatic check.
CREATE TABLE wecan.media_files (
    id uuid PRIMARY KEY,
    owner_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    purpose smallint NOT NULL CHECK (purpose = 1),
    storage_key text NOT NULL UNIQUE CHECK (storage_key ~ '^[0-9a-f]{32}$'),
    state smallint NOT NULL CHECK (state BETWEEN 1 AND 4),
    position smallint CHECK (position BETWEEN 1 AND 4),
    replaces_id uuid,
    shows_face boolean NOT NULL DEFAULT false,
    refusal smallint CHECK (refusal BETWEEN 1 AND 4),
    uploaded_at timestamptz NOT NULL,
    decided_at timestamptz CHECK (decided_at >= uploaded_at),
    decided_by uuid REFERENCES wecan.staff_accounts ON DELETE RESTRICT,
    removed_at timestamptz CHECK (removed_at >= uploaded_at),
    CONSTRAINT media_files_position_key UNIQUE (owner_id, purpose, position) DEFERRABLE INITIALLY DEFERRED,
    CHECK (state IN (1, 2) OR position IS NULL),
    CHECK (state <> 2 OR position IS NOT NULL),
    CHECK (state <> 1 OR (position IS NULL) = (replaces_id IS NOT NULL)),
    CHECK ((state = 3) = (refusal IS NOT NULL)),
    CHECK ((state = 4) = (removed_at IS NOT NULL)),
    CHECK (state = 1 OR state = 4 OR decided_at IS NOT NULL)
);
-- One picture at a time waits to replace another.
CREATE UNIQUE INDEX media_files_replacement_key ON wecan.media_files(replaces_id) WHERE state = 1;
CREATE INDEX media_files_owner_idx ON wecan.media_files(owner_id, uploaded_at);
CREATE INDEX media_files_waiting_idx ON wecan.media_files(uploaded_at) WHERE state = 1;
CREATE INDEX media_files_ended_idx ON wecan.media_files(state) WHERE state IN (3, 4);

-- Files that the storage has to delete. A key is written here before its files are, and taken out when the picture is
-- saved, so an upload that breaks off leaves nothing behind.
CREATE TABLE wecan.media_removals (
    storage_key text PRIMARY KEY,
    due_at timestamptz NOT NULL
);
CREATE INDEX media_removals_due_idx ON wecan.media_removals(due_at);

-- However a row disappears, its files follow.
CREATE FUNCTION wecan.remove_media_files()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    INSERT INTO wecan.media_removals (storage_key, due_at) VALUES (OLD.storage_key, now())
    ON CONFLICT (storage_key) DO UPDATE SET due_at = EXCLUDED.due_at;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.remove_media_files() FROM PUBLIC;
CREATE TRIGGER remove_media_files AFTER DELETE ON wecan.media_files
    FOR EACH ROW EXECUTE FUNCTION wecan.remove_media_files();

-- The photo that others see first: the first approved one that shows the person's face, or null. A profile without one
-- cannot be shown (C6, C38).
CREATE FUNCTION wecan.main_photo(account uuid)
RETURNS uuid
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT id FROM wecan.media_files
    WHERE owner_id = account AND purpose = 1 AND state = 2 AND shows_face
    ORDER BY position LIMIT 1
$$;
REVOKE ALL ON FUNCTION wecan.main_photo(uuid) FROM PUBLIC;

-- Hides a profile that lost its last photo with a face. It locks the profile first, as showing a profile does, so the
-- two never pass each other.
CREATE FUNCTION wecan.hide_without_photo()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    PERFORM FROM wecan.discovery_profiles WHERE user_id = OLD.owner_id FOR UPDATE;
    IF wecan.main_photo(OLD.owner_id) IS NULL THEN
        UPDATE wecan.discovery_profiles SET visible_since = NULL, consent_document_id = NULL
        WHERE user_id = OLD.owner_id AND visible_since IS NOT NULL;
    END IF;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.hide_without_photo() FROM PUBLIC;
CREATE TRIGGER hide_without_photo AFTER UPDATE OF state, shows_face OR DELETE ON wecan.media_files
    FOR EACH ROW WHEN (OLD.state = 2 AND OLD.shows_face) EXECUTE FUNCTION wecan.hide_without_photo();

-- Changes of one person's photos take turns.
CREATE FUNCTION wecan.lock_photos(account uuid)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT pg_advisory_xact_lock(hashtextextended('wecan.photos:' || account::text, 0))
$$;
REVOKE ALL ON FUNCTION wecan.lock_photos(uuid) FROM PUBLIC;

-- Takes a photo away. The one that waited to replace it gets its place. Returns whether there was one to take away.
CREATE FUNCTION wecan.remove_photo(photo uuid, at timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    person uuid;
    place smallint;
BEGIN
    SELECT owner_id INTO person FROM wecan.media_files WHERE id = photo;
    IF person IS NULL THEN
        RETURN false;
    END IF;
    PERFORM wecan.lock_photos(person);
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
REVOKE ALL ON FUNCTION wecan.remove_photo(uuid, timestamptz) FROM PUBLIC;

-- A photo that a report still shows is kept for staff, like the copied text, and no longer (requirements section 19).
CREATE FUNCTION wecan.is_reported_photo(photo uuid, person uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (SELECT FROM wecan.reports r WHERE r.subject_id = person AND r.content_copy->'photos' ? photo::text)
$$;
REVOKE ALL ON FUNCTION wecan.is_reported_photo(uuid, uuid) FROM PUBLIC;

-- A report about a profile now names the photos that were shown.
CREATE OR REPLACE FUNCTION wecan.profile_report_copy(account uuid)
RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT jsonb_build_object('displayName', n.display_name, 'username', u.username, 'bio', p.bio,
        'photos', (SELECT coalesce(jsonb_agg(m.id ORDER BY m.position), '[]') FROM wecan.media_files m
                   WHERE m.owner_id = u.id AND m.purpose = 1 AND m.state = 2))
    FROM wecan.users u
    JOIN wecan.user_profiles n ON n.user_id = u.id
    LEFT JOIN wecan.discovery_profiles p ON p.user_id = u.id
    WHERE u.id = account AND u.status <> 5 AND u.username IS NOT NULL
$$;

-- target_type 4: one photo of a profile, while it is shown.
ALTER TABLE wecan.reports DROP CONSTRAINT reports_target_type_check;
ALTER TABLE wecan.reports ADD CONSTRAINT reports_target_type_check CHECK (target_type BETWEEN 1 AND 4);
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
$$;

-- 4: the photo is taken away. The other kinds are as before.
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
    END CASE;
END $$;

-- kind 2: a photo that waits for its check. One of an account that is not active waits until the person is back.
CREATE OR REPLACE VIEW wecan.staff_queue AS
SELECT 1::smallint AS kind, id AS item_id, target_type, subject_id, is_urgent, opened_at AS waiting_since
FROM wecan.report_cases WHERE closed_at IS NULL
UNION ALL
SELECT 2::smallint, m.id, NULL::smallint, m.owner_id, false, m.uploaded_at
FROM wecan.media_files m JOIN wecan.users u ON u.id = m.owner_id AND u.status = 1
WHERE m.state = 1;

-- kind 7: a photo was approved, 8: a photo was refused.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 8);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 8);

-- kind 14: photo approved, 15: photo refused, 16: photo removed later. photo_id has no reference, because the picture
-- does not stay as long as the record. Why a photo was refused is its refusal, so the first two need no reason.
ALTER TABLE wecan.staff_actions
    ADD COLUMN photo_id uuid,
    ADD COLUMN refusal smallint CHECK (refusal BETWEEN 1 AND 4),
    DROP CONSTRAINT staff_actions_kind_check,
    ADD CONSTRAINT staff_actions_kind_check CHECK (kind BETWEEN 1 AND 16),
    DROP CONSTRAINT staff_actions_person,
    ADD CONSTRAINT staff_actions_person
        CHECK ((kind BETWEEN 6 AND 11 OR kind BETWEEN 14 AND 16) = (subject_user_id IS NOT NULL)),
    DROP CONSTRAINT staff_actions_rule,
    ADD CONSTRAINT staff_actions_rule CHECK ((kind BETWEEN 7 AND 10 OR kind = 16) = (rule IS NOT NULL)),
    DROP CONSTRAINT staff_actions_decision,
    ADD CONSTRAINT staff_actions_decision CHECK (kind < 6 OR kind IN (14, 15) OR reason IS NOT NULL),
    ADD CONSTRAINT staff_actions_photo CHECK ((kind BETWEEN 14 AND 16) = (photo_id IS NOT NULL)),
    ADD CONSTRAINT staff_actions_refusal CHECK ((kind = 15) = (refusal IS NOT NULL));

COMMIT;

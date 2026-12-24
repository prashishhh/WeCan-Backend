-- Posts and replies of communities, and activities that belong to one (step D11, part 2; Discovery requirements section 9,
-- decisions C23, C27 and C33).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- What members write. A deleted text leaves its place, so the replies of others stay readable. author_id: forgotten when
-- the author's account is deleted (decision C27). client_id: given by the app, the same for every attempt to send it.
CREATE TABLE wecan.community_posts (
    id uuid PRIMARY KEY,
    community_id uuid NOT NULL REFERENCES wecan.communities ON DELETE CASCADE,
    author_id uuid REFERENCES wecan.users ON DELETE RESTRICT,
    client_id uuid NOT NULL,
    text text CHECK (text ~ '[^[:space:]]' AND length(text) <= 2000),
    created_at timestamptz NOT NULL,
    deleted_at timestamptz CHECK (deleted_at >= created_at),
    CHECK ((text IS NULL) = (deleted_at IS NOT NULL)),
    CHECK (author_id IS NOT NULL OR text IS NULL),
    UNIQUE (author_id, client_id)
);
CREATE INDEX community_posts_list_idx ON wecan.community_posts(community_id, created_at DESC, id DESC);
CREATE INDEX community_posts_author_idx ON wecan.community_posts(author_id, created_at DESC);
CREATE INDEX community_posts_deleted_idx ON wecan.community_posts(deleted_at) WHERE deleted_at IS NOT NULL;

CREATE TABLE wecan.community_replies (
    id uuid PRIMARY KEY,
    post_id uuid NOT NULL REFERENCES wecan.community_posts ON DELETE CASCADE,
    author_id uuid REFERENCES wecan.users ON DELETE RESTRICT,
    client_id uuid NOT NULL,
    text text CHECK (text ~ '[^[:space:]]' AND length(text) <= 1000),
    created_at timestamptz NOT NULL,
    deleted_at timestamptz CHECK (deleted_at >= created_at),
    CHECK ((text IS NULL) = (deleted_at IS NOT NULL)),
    CHECK (author_id IS NOT NULL OR text IS NULL),
    UNIQUE (author_id, client_id)
);
CREATE INDEX community_replies_list_idx ON wecan.community_replies(post_id, created_at, id);
CREATE INDEX community_replies_author_idx ON wecan.community_replies(author_id, created_at DESC);

-- Up to which moment a member has seen the posts. Everything before they joined counts as seen.
ALTER TABLE wecan.community_members ADD COLUMN posts_read_at timestamptz;

-- The rules about who sees a community, in one place for every feature that shows something of one.
-- Its owner always sees it, and its members from the day staff opened it, also when it is closed. Others do while it goes
-- on, when it is listed or they asked or were invited. For a banned person it does not exist. A block hides no community,
-- because it belongs to a group and not to one person.
CREATE FUNCTION wecan.sees_community(viewer uuid, community uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (
        SELECT FROM wecan.communities c
        LEFT JOIN wecan.community_members me ON me.community_id = c.id AND me.user_id = viewer
        WHERE c.id = community AND c.removed_at IS NULL
          AND (me.role = 4
               OR (c.opened_at IS NOT NULL AND me.state = 2)
               OR (c.state IN (3, 4) AND me.state IS DISTINCT FROM 6
                   AND (c.visibility < 3 OR me.state IN (1, 7)))))
$$;
REVOKE ALL ON FUNCTION wecan.sees_community(uuid, uuid) FROM PUBLIC;

-- What members write is open to everyone in a public community, and to its members in every other one.
CREATE FUNCTION wecan.reads_community(viewer uuid, community uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT wecan.sees_community(viewer, community)
       AND (EXISTS (SELECT FROM wecan.communities WHERE id = community AND visibility = 1)
            OR EXISTS (SELECT FROM wecan.community_members
                       WHERE community_id = community AND user_id = viewer AND state = 2))
$$;
REVOKE ALL ON FUNCTION wecan.reads_community(uuid, uuid) FROM PUBLIC;

-- Whether a person may make a plan in the name of a community: its members while it is active.
CREATE FUNCTION wecan.may_link_community(person uuid, community uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (SELECT FROM wecan.communities c
                   JOIN wecan.community_members m ON m.community_id = c.id AND m.user_id = person AND m.state = 2
                   WHERE c.id = community AND c.state = 3)
$$;
REVOKE ALL ON FUNCTION wecan.may_link_community(uuid, uuid) FROM PUBLIC;

-- The community of a plan, for a viewer who sees that community, and whether they are a member. A plan belongs to it only
-- while its host is a member, so removing a person takes their plans off its page.
CREATE FUNCTION wecan.community_link(viewer uuid, host uuid, community uuid)
RETURNS TABLE (id uuid, name text, is_member boolean)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT c.id, c.name, EXISTS (SELECT FROM wecan.community_members m
                                 WHERE m.community_id = c.id AND m.user_id = viewer AND m.state = 2)
    FROM wecan.communities c
    WHERE c.id = community AND wecan.sees_community(viewer, c.id)
      AND EXISTS (SELECT FROM wecan.community_members h
                  WHERE h.community_id = c.id AND h.user_id = host AND h.state = 2)
$$;
REVOKE ALL ON FUNCTION wecan.community_link(uuid, uuid, uuid) FROM PUBLIC;

-- visibility 3: the members of one community. An invite-only activity names none, because its title would tell the
-- community about it. Only drafts of communities are ever deleted, and no activity can name one.
ALTER TABLE wecan.activities
    ADD COLUMN community_id uuid REFERENCES wecan.communities ON DELETE RESTRICT,
    DROP CONSTRAINT activities_visibility_check,
    ADD CONSTRAINT activities_visibility_check CHECK (visibility BETWEEN 1 AND 3),
    ADD CONSTRAINT activities_community_check
        CHECK ((visibility <> 3 OR community_id IS NOT NULL) AND (visibility <> 2 OR community_id IS NULL));
CREATE INDEX activities_community_idx ON wecan.activities(community_id, starts_at, id)
    WHERE state = 2 AND community_id IS NOT NULL;

-- kind 25: somebody replied to a post of the recipient. The subject is the post, which has one notification at a time.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 25);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 25);

-- Type 9 is a post and 10 a reply, by anyone who can read it but its author, also after a block. The rest is as before.
ALTER TABLE wecan.reports DROP CONSTRAINT reports_target_type_check;
ALTER TABLE wecan.reports ADD CONSTRAINT reports_target_type_check CHECK (target_type BETWEEN 1 AND 10);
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
$$;

-- 9 and 10: the text is deleted and its place stays. The other kinds are as before.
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
    END CASE;
END $$;

COMMIT;

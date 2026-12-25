-- Communities, their members and roles, and the check of new content by staff (step D11, part 1; Discovery requirements
-- section 9, decisions C18, C26, C27 and C33). Posts follow with part 2.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- A group around a topic. state: 1 draft, 2 waiting for staff, 3 active, 4 read-only without an owner, 5 closed.
-- scope: 1 local, 2 regional, 3 global. visibility: 1 public, 2 private: listed, with its content for members, 3
-- invite-only: never listed. joining: 1 open, 2 an admin approves.
-- founder_id: who created it, which counts for the limit on new communities whatever became of their membership.
-- refusal: what staff wrote when they refused the last check. former_owner_id: whose account ended while no admin could
-- take over. removed_at: staff took it down after a report. It is then shown to nobody.
CREATE TABLE wecan.communities (
    id uuid PRIMARY KEY,
    state smallint NOT NULL DEFAULT 1 CHECK (state BETWEEN 1 AND 5),
    name text NOT NULL CHECK (name ~ '[^[:space:]]' AND length(name) <= 80),
    description text NOT NULL CHECK (description ~ '[^[:space:]]' AND length(description) <= 1000),
    rules text NOT NULL CHECK (rules ~ '[^[:space:]]' AND length(rules) <= 2000),
    category_code text COLLATE "C" NOT NULL REFERENCES wecan.activity_categories ON DELETE RESTRICT,
    scope smallint NOT NULL CHECK (scope BETWEEN 1 AND 3),
    area_code text COLLATE "C" REFERENCES wecan.areas ON DELETE RESTRICT,
    visibility smallint NOT NULL CHECK (visibility BETWEEN 1 AND 3),
    joining smallint NOT NULL CHECK (joining BETWEEN 1 AND 2),
    refusal text CHECK (length(refusal) <= 500),
    founder_id uuid NOT NULL REFERENCES wecan.users ON DELETE RESTRICT,
    former_owner_id uuid REFERENCES wecan.users ON DELETE RESTRICT,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL CHECK (updated_at >= created_at),
    opened_at timestamptz CHECK (opened_at >= created_at),
    read_only_at timestamptz CHECK (read_only_at >= created_at),
    closed_at timestamptz CHECK (closed_at >= created_at),
    removed_at timestamptz,
    CHECK (scope <> 1 OR area_code IS NOT NULL),
    CHECK (scope <> 3 OR area_code IS NULL),
    CHECK (state NOT IN (3, 4) OR opened_at IS NOT NULL),
    CHECK ((state = 4) = (read_only_at IS NOT NULL)),
    CHECK (state <> 4 OR former_owner_id IS NOT NULL),
    CHECK ((state = 5) = (closed_at IS NOT NULL)),
    CHECK (removed_at IS NULL OR state = 5)
);
CREATE INDEX communities_list_idx ON wecan.communities(opened_at DESC, id DESC) WHERE state = 3 AND visibility < 3;
CREATE INDEX communities_founder_idx ON wecan.communities(founder_id, created_at DESC);
CREATE INDEX communities_read_only_idx ON wecan.communities(read_only_at) WHERE state = 4;
CREATE INDEX communities_closed_idx ON wecan.communities(closed_at) WHERE state = 5 AND opened_at IS NULL;

-- Everyone who has to do with a community. role: 1 member, 2 moderator, 3 admin, 4 owner. state: 1 pending, 2 accepted,
-- 3 declined, 4 left or withdrawn, 5 removed, 6 banned, 7 invited. role_at: since when the person has the role, which
-- decides who is the longest-serving admin. needs_approval: the person was removed once, so also an open community asks its
-- admins before they come back. created_at: when the request, invitation or membership began that state speaks of.
CREATE TABLE wecan.community_members (
    community_id uuid NOT NULL REFERENCES wecan.communities ON DELETE CASCADE,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    role smallint NOT NULL DEFAULT 1 CHECK (role BETWEEN 1 AND 4),
    state smallint NOT NULL CHECK (state BETWEEN 1 AND 7),
    created_at timestamptz NOT NULL,
    joined_at timestamptz,
    role_at timestamptz,
    invited_at timestamptz,
    invited_by uuid REFERENCES wecan.users ON DELETE SET NULL,
    needs_approval boolean NOT NULL DEFAULT false,
    closed_at timestamptz CHECK (closed_at >= created_at),
    PRIMARY KEY (community_id, user_id),
    CHECK (role = 1 OR state = 2),
    CHECK (state <> 2 OR (joined_at IS NOT NULL AND role_at IS NOT NULL)),
    CHECK (state <> 7 OR invited_at IS NOT NULL),
    CHECK ((state BETWEEN 3 AND 6) = (closed_at IS NOT NULL))
);
CREATE UNIQUE INDEX community_members_one_owner_key ON wecan.community_members(community_id) WHERE role = 4;
CREATE INDEX community_members_list_idx ON wecan.community_members(community_id, state, joined_at DESC);
CREATE INDEX community_members_user_idx ON wecan.community_members(user_id, state);
CREATE INDEX community_members_inviter_idx ON wecan.community_members(invited_by) WHERE invited_by IS NOT NULL;
CREATE INDEX community_members_ended_idx ON wecan.community_members(closed_at) WHERE state IN (3, 4) AND NOT needs_approval;

-- Content that staff check before others see it (decisions C17, C18 and C20). Communities are the first kind; events and
-- listings join with their steps. target_type has the numbers of wecan.reports. content is a copy of what was sent, so
-- staff decide about exactly that text and read no table of a feature.
CREATE TABLE wecan.content_checks (
    id uuid PRIMARY KEY,
    target_type smallint NOT NULL CHECK (target_type = 8),
    target_id uuid NOT NULL,
    owner_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    content jsonb NOT NULL,
    sent_at timestamptz NOT NULL,
    decided_at timestamptz CHECK (decided_at >= sent_at),
    decided_by uuid REFERENCES wecan.staff_accounts ON DELETE RESTRICT,
    is_approved boolean,
    CHECK ((decided_at IS NULL) = (is_approved IS NULL))
);
CREATE UNIQUE INDEX content_checks_one_open_key ON wecan.content_checks(target_type, target_id)
    WHERE decided_at IS NULL;
CREATE INDEX content_checks_waiting_idx ON wecan.content_checks(sent_at) WHERE decided_at IS NULL;
CREATE INDEX content_checks_owner_idx ON wecan.content_checks(owner_id);
CREATE INDEX content_checks_decided_idx ON wecan.content_checks(decided_at) WHERE decided_at IS NOT NULL;

-- Sends something to staff, or takes it back while nobody decided. No role of a feature can change the state itself, so
-- nothing opens without staff.
CREATE FUNCTION wecan.send_check(kind smallint, target uuid, owner uuid, copy jsonb, moment timestamptz)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    UPDATE wecan.communities SET state = 2, refusal = NULL WHERE kind = 8 AND id = target AND state = 1;
    INSERT INTO wecan.content_checks (id, target_type, target_id, owner_id, content, sent_at)
    VALUES (gen_random_uuid(), kind, target, owner, copy, moment)
$$;
REVOKE ALL ON FUNCTION wecan.send_check(smallint, uuid, uuid, jsonb, timestamptz) FROM PUBLIC;
CREATE FUNCTION wecan.withdraw_check(kind smallint, target uuid)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    DELETE FROM wecan.content_checks WHERE target_type = kind AND target_id = target AND decided_at IS NULL
$$;
REVOKE ALL ON FUNCTION wecan.withdraw_check(smallint, uuid) FROM PUBLIC;

-- Carries out the decision about a check and answers whether it still waited. Each feature adds its own kind. The record
-- is locked before its check, as its owner's own changes do. Nothing opens while its owner's account is not active.
CREATE FUNCTION wecan.decide_check(check_id uuid, approved boolean, message text, staff uuid, moment timestamptz)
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
    PERFORM FROM wecan.communities WHERE id = item.target_id FOR UPDATE;
    UPDATE wecan.content_checks
    SET decided_at = greatest(moment, sent_at), decided_by = staff, is_approved = approved
    WHERE id = check_id AND decided_at IS NULL;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    UPDATE wecan.communities
    SET state = CASE WHEN approved THEN 3 ELSE 1 END,
        opened_at = CASE WHEN approved THEN greatest(moment, created_at) END,
        refusal = CASE WHEN approved THEN NULL ELSE message END
    WHERE id = item.target_id AND state = 2;
    RETURN FOUND;
END $$;
REVOKE ALL ON FUNCTION wecan.decide_check(uuid, boolean, text, uuid, timestamptz) FROM PUBLIC;

-- kind 19: staff opened a community, 20: refused it, 21: people ask to join a community of the recipient, one
-- notification until nobody waits, 22: the request was accepted, 23: the recipient is invited, 24: their role changed.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 24);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 24);

-- Takes the notification about waiting requests back from everyone who answers them, once nobody waits.
CREATE FUNCTION wecan.settle_community_requests(community uuid, moment timestamptz)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
    SELECT 21, user_id, community, true, moment FROM wecan.community_members
    WHERE community_id = community AND state = 2 AND role >= 3
      AND NOT EXISTS (SELECT FROM wecan.community_members WHERE community_id = community AND state = 1)
$$;
REVOKE ALL ON FUNCTION wecan.settle_community_requests(uuid, timestamptz) FROM PUBLIC;

-- Closes a community, whoever or whatever ends it. Waiting requests and invitations are withdrawn, and so is its check.
CREATE FUNCTION wecan.close_community(community uuid, moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    UPDATE wecan.communities SET state = 5, closed_at = greatest(moment, created_at), read_only_at = NULL
    WHERE id = community AND state < 5;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    PERFORM wecan.withdraw_check(8::smallint, community);
    INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
    SELECT 23, user_id, community, true, moment FROM wecan.community_members WHERE community_id = community AND state = 7;
    UPDATE wecan.community_members SET state = 4, invited_by = NULL, closed_at = greatest(moment, created_at)
    WHERE community_id = community AND state IN (1, 7);
    PERFORM wecan.settle_community_requests(community, moment);
    RETURN true;
END $$;
REVOKE ALL ON FUNCTION wecan.close_community(uuid, timestamptz) FROM PUBLIC;

-- Decision C26: when the account of an owner stops being active, the longest-serving admin with an active account takes
-- over. Without one, the community is read-only until staff name an owner. The former owner stays as a member. Their
-- other requests and invitations are withdrawn. A draft waits for its owner, and staff see no check of theirs meanwhile.
CREATE FUNCTION wecan.end_communities_with_account()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    part record;
    heir uuid;
    moment timestamptz := statement_timestamp();
BEGIN
    PERFORM FROM wecan.users
    WHERE id <> NEW.id AND id IN (
        SELECT o.user_id FROM wecan.community_members m
        JOIN wecan.community_members o ON o.community_id = m.community_id AND o.role >= 3
        WHERE m.user_id = NEW.id AND (m.role = 4 OR m.state IN (1, 7)))
    ORDER BY id FOR KEY SHARE;
    FOR part IN
        SELECT c.id, m.role FROM wecan.communities c JOIN wecan.community_members m ON m.community_id = c.id
        WHERE m.user_id = NEW.id AND c.state = 3 AND (m.role = 4 OR m.state IN (1, 7))
        ORDER BY c.id FOR UPDATE OF c
    LOOP
        IF part.role = 4 THEN
            SELECT m.user_id INTO heir FROM wecan.community_members m
            JOIN wecan.users u ON u.id = m.user_id AND u.status = 1
            WHERE m.community_id = part.id AND m.role = 3
            ORDER BY m.role_at, m.user_id LIMIT 1;
            UPDATE wecan.community_members SET role = 1, role_at = greatest(moment, joined_at)
            WHERE community_id = part.id AND user_id = NEW.id;
            IF heir IS NULL THEN
                UPDATE wecan.communities
                SET state = 4, read_only_at = greatest(moment, created_at), former_owner_id = NEW.id
                WHERE id = part.id;
            ELSE
                UPDATE wecan.community_members SET role = 4, role_at = greatest(moment, joined_at)
                WHERE community_id = part.id AND user_id = heir;
                INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
                VALUES (24, heir, part.id, false, moment);
            END IF;
        ELSE
            UPDATE wecan.community_members SET state = 4, invited_by = NULL, closed_at = greatest(moment, created_at)
            WHERE community_id = part.id AND user_id = NEW.id;
            PERFORM wecan.settle_community_requests(part.id, moment);
        END IF;
    END LOOP;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.end_communities_with_account() FROM PUBLIC;
CREATE TRIGGER end_communities_with_account AFTER UPDATE OF status ON wecan.users
    FOR EACH ROW WHEN (OLD.status = 1 AND NEW.status <> 1) EXECUTE FUNCTION wecan.end_communities_with_account();

-- Staff make a member the owner of a read-only community, which opens it again (decision C26).
CREATE FUNCTION wecan.name_community_owner(community uuid, person uuid, moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    PERFORM FROM wecan.users WHERE id = person AND status = 1 FOR SHARE;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    PERFORM FROM wecan.communities WHERE id = community AND state = 4 FOR UPDATE;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    UPDATE wecan.community_members SET role = 4, role_at = greatest(moment, joined_at)
    WHERE community_id = community AND user_id = person AND state = 2;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    UPDATE wecan.communities SET state = 3, read_only_at = NULL, former_owner_id = NULL WHERE id = community;
    RETURN true;
END $$;
REVOKE ALL ON FUNCTION wecan.name_community_owner(uuid, uuid, timestamptz) FROM PUBLIC;

-- kind 3: content that waits for its check, 4: a read-only community that needs an owner.
CREATE OR REPLACE VIEW wecan.staff_queue AS
SELECT 1::smallint AS kind, id AS item_id, target_type, subject_id, is_urgent, opened_at AS waiting_since
FROM wecan.report_cases WHERE closed_at IS NULL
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
FROM wecan.communities c WHERE c.state = 4;

-- kind 17: content approved, 18: content refused, where the reason is what its owner was told, 19: owner of a community
-- named. record_type and record_id name what the decision was about, without a reference, because the record outlives it.
ALTER TABLE wecan.staff_actions
    ADD COLUMN record_type smallint,
    ADD COLUMN record_id uuid,
    DROP CONSTRAINT staff_actions_kind_check,
    ADD CONSTRAINT staff_actions_kind_check CHECK (kind BETWEEN 1 AND 19),
    DROP CONSTRAINT staff_actions_person,
    ADD CONSTRAINT staff_actions_person
        CHECK ((kind BETWEEN 6 AND 11 OR kind BETWEEN 14 AND 19) = (subject_user_id IS NOT NULL)),
    DROP CONSTRAINT staff_actions_decision,
    ADD CONSTRAINT staff_actions_decision CHECK (kind < 6 OR kind IN (14, 15, 17) OR reason IS NOT NULL),
    ADD CONSTRAINT staff_actions_record
        CHECK ((kind BETWEEN 17 AND 19) = (record_id IS NOT NULL) AND (record_id IS NULL) = (record_type IS NULL));

-- A block also takes back the invitations of the one to the other. In a shared community both stay members. The rest is
-- as before.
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

-- Type 8 is a community that was open at some time, for its owner's profile and by anyone but them. One without an owner
-- has only posts to report.
ALTER TABLE wecan.reports DROP CONSTRAINT reports_target_type_check;
ALTER TABLE wecan.reports ADD CONSTRAINT reports_target_type_check CHECK (target_type BETWEEN 1 AND 8);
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
$$;

-- 8: the community is closed and shown to nobody. The other kinds are as before.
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
    END CASE;
END $$;

COMMIT;

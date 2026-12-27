-- Swiping in People (decision C49): private choices about the cards, and the connection of two people who both want it.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- 8 swiping. It opens the cards of People and works only while People is open too.
ALTER TABLE wecan.feature_switches
    DROP CONSTRAINT feature_switches_feature_check,
    ADD CONSTRAINT feature_switches_feature_check CHECK (feature BETWEEN 1 AND 8);
INSERT INTO wecan.feature_switches (feature) VALUES (8);

-- What one person decided about the card of another: true, they would like to connect; false, not now. Nobody but the
-- person themselves ever learns of a row. It counts until expires_at, and the last choice replaces the one before.
CREATE TABLE wecan.people_choices (
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    other_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    wants_contact boolean NOT NULL,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL CHECK (expires_at > created_at),
    PRIMARY KEY (user_id, other_id),
    CHECK (user_id <> other_id)
);
CREATE INDEX people_choices_other_idx ON wecan.people_choices(other_id);
CREATE INDEX people_choices_expiry_idx ON wecan.people_choices(expires_at);

-- A connection that began because both chose it. Nobody asked, so it does not count towards the requests of a day.
ALTER TABLE wecan.connections ADD COLUMN is_match boolean NOT NULL DEFAULT false;

-- kind: 58 both people want to connect. It is told to the one who chose first.
ALTER TABLE wecan.outbox_events
    DROP CONSTRAINT outbox_events_kind_check,
    ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 58);
ALTER TABLE wecan.notifications
    DROP CONSTRAINT notifications_kind_check,
    ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 58);

-- A block also removes what the two chose about each other. The rest is as before.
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
    DELETE FROM wecan.people_choices
    WHERE (user_id = one AND other_id = other) OR (user_id = other AND other_id = one);
    DELETE FROM wecan.outbox_events
    WHERE (recipient_id = one AND actor_id = other) OR (recipient_id = other AND actor_id = one);
    DELETE FROM wecan.notifications
    WHERE (user_id = one AND actor_id = other) OR (user_id = other AND actor_id = one);
END $$;

COMMIT;

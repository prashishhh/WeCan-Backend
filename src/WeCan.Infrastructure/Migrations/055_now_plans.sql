-- WE CAN NOW for its page in the app (decision C51): a running session can be made longer, a person hears when an
-- accepted plan falls through, and open apps hear that a session or an invitation of their own changed.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- kind: 59 an accepted WE CAN NOW plan fell through. It is told to the one who did not end it.
ALTER TABLE wecan.outbox_events
    DROP CONSTRAINT outbox_events_kind_check,
    ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 59);
ALTER TABLE wecan.notifications
    DROP CONSTRAINT notifications_kind_check,
    ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 59);

-- Moves the end of an open session to a later time. The table keeps the limit of two hours from its start. The notice
-- about the old end is taken back, so the publisher hears of the new one. The chats the session opened stay open 24 hours
-- after the new end (decision C11). One that ended early, as after a block, does not end at that time and stays closed.
CREATE FUNCTION wecan.extend_now_session(session uuid, new_end timestamptz, moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    old wecan.now_sessions;
    link record;
BEGIN
    SELECT * INTO old FROM wecan.now_sessions
    WHERE id = session AND status <= 3 AND ends_at > moment AND ends_at < new_end FOR UPDATE;
    IF old.id IS NULL THEN
        RETURN false;
    END IF;
    UPDATE wecan.now_sessions SET ends_at = new_end, ending_told_at = NULL WHERE id = session;
    IF old.ending_told_at IS NOT NULL THEN
        INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
        VALUES (11, old.user_id, session, true, moment);
    END IF;
    FOR link IN
        SELECT l.source_id, l.conversation_id
        FROM wecan.now_invitations i JOIN wecan.conversation_links l ON l.kind = 2 AND l.source_id = i.id
        WHERE i.session_id = session AND i.accepted_at IS NOT NULL ORDER BY l.conversation_id
    LOOP
        PERFORM FROM wecan.conversations WHERE id = link.conversation_id FOR UPDATE;
        UPDATE wecan.conversation_links SET ends_at = new_end + interval '24 hours'
        WHERE kind = 2 AND source_id = link.source_id AND ends_at = old.ends_at + interval '24 hours';
        IF FOUND THEN
            PERFORM wecan.signal_live('conversation', link.conversation_id,
                                      (SELECT array_agg(user_id) FROM wecan.conversation_members
                                       WHERE conversation_id = link.conversation_id AND left_at IS NULL));
        END IF;
    END LOOP;
    RETURN true;
END $$;
REVOKE ALL ON FUNCTION wecan.extend_now_session(uuid, timestamptz, timestamptz) FROM PUBLIC;

-- Tells the open apps that WE CAN NOW changed for them, whoever or whatever changed it. The signal names nothing, and the
-- app reads its own session and invitations again. The list of other people's sessions has no signal.
CREATE FUNCTION wecan.signal_now_session()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    people uuid[] := ARRAY[NEW.user_id];
BEGIN
    -- A new end concerns everybody who still waits or was accepted. A pause does not show in their lists.
    IF TG_OP = 'UPDATE' AND (NEW.status > 3 OR NEW.ends_at <> OLD.ends_at) THEN
        people := people || ARRAY(SELECT inviter_id FROM wecan.now_invitations
                                  WHERE session_id = NEW.id AND status <= 2);
    END IF;
    PERFORM wecan.signal_live('now', NULL, people);
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.signal_now_session() FROM PUBLIC;
CREATE TRIGGER signal_new_now_session AFTER INSERT ON wecan.now_sessions
    FOR EACH ROW EXECUTE FUNCTION wecan.signal_now_session();
CREATE TRIGGER signal_now_session AFTER UPDATE OF status, ends_at ON wecan.now_sessions
    FOR EACH ROW WHEN (NEW.status <> OLD.status OR NEW.ends_at <> OLD.ends_at)
    EXECUTE FUNCTION wecan.signal_now_session();

-- A waiting invitation that is declined, or cancelled by a block, stays silent for its sender. One that expires does so
-- with its session, which tells everybody already.
CREATE FUNCTION wecan.signal_now_invitation()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    people uuid[] := ARRAY(SELECT user_id FROM wecan.now_sessions WHERE id = NEW.session_id);
BEGIN
    IF TG_OP = 'INSERT' OR OLD.status <> 1 OR NEW.status NOT IN (3, 4) THEN
        people := people || NEW.inviter_id;
    END IF;
    PERFORM wecan.signal_live('now', NULL, people);
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.signal_now_invitation() FROM PUBLIC;
CREATE TRIGGER signal_new_now_invitation AFTER INSERT ON wecan.now_invitations
    FOR EACH ROW EXECUTE FUNCTION wecan.signal_now_invitation();
CREATE TRIGGER signal_now_invitation AFTER UPDATE OF status ON wecan.now_invitations
    FOR EACH ROW WHEN (NEW.status <> OLD.status AND NEW.status <> 5)
    EXECUTE FUNCTION wecan.signal_now_invitation();

COMMIT;

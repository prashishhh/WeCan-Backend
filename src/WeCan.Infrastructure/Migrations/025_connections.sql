-- Connections, the notification list and the outbox (step D3, Discovery requirements sections 8 and 13).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- One row is one request and, once accepted, the connection it became. The two accounts are stored in a fixed order, so
-- one index can allow a pair only one open row, whoever asked.
-- status: 1 pending, 2 accepted, 3 declined, 4 cancelled, 5 expired, 6 removed.
-- Declined rows are kept, because they decide whether the same person may ask again (decision C12). The introduction is
-- emptied some time after the request closes.
CREATE TABLE wecan.connections (
    id uuid PRIMARY KEY,
    low_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    high_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    requester_id uuid NOT NULL,
    status smallint NOT NULL DEFAULT 1 CHECK (status BETWEEN 1 AND 6),
    introduction text CHECK (introduction ~ '[^[:space:]]' AND length(introduction) <= 200),
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL CHECK (expires_at > created_at),
    accepted_at timestamptz CHECK (accepted_at >= created_at),
    closed_at timestamptz CHECK (closed_at >= created_at),
    CHECK (low_id < high_id),
    CHECK (requester_id IN (low_id, high_id)),
    CHECK ((status IN (2, 6)) = (accepted_at IS NOT NULL)),
    CHECK ((status > 2) = (closed_at IS NOT NULL))
);
CREATE UNIQUE INDEX connections_one_open_key ON wecan.connections(low_id, high_id) WHERE status <= 2;
CREATE INDEX connections_low_idx ON wecan.connections(low_id, status);
CREATE INDEX connections_high_idx ON wecan.connections(high_id, status);
CREATE INDEX connections_requester_idx ON wecan.connections(requester_id, created_at DESC);
CREATE INDEX connections_expiry_idx ON wecan.connections(expires_at) WHERE status = 1;
CREATE INDEX connections_closed_idx ON wecan.connections(closed_at) WHERE status > 2;

-- What happened, saved in the transaction of the action itself. A background service turns each row into a notification
-- and removes it, so a crash between the two loses nothing. The numbers follow the order of the actions of one record,
-- because each action waits for the one before it.
-- kind: 1 connection request received, 2 connection request accepted.
-- is_withdrawal takes back the notification of the same kind, recipient and subject, for something that is over.
CREATE TABLE wecan.outbox_events (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    kind smallint NOT NULL CHECK (kind BETWEEN 1 AND 2),
    recipient_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    actor_id uuid REFERENCES wecan.users ON DELETE CASCADE,
    subject_id uuid NOT NULL,
    is_withdrawal boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL
);
CREATE INDEX outbox_events_recipient_idx ON wecan.outbox_events(recipient_id);
CREATE INDEX outbox_events_actor_idx ON wecan.outbox_events(actor_id);

-- A notification names a record and holds no text of it.
CREATE TABLE wecan.notifications (
    id uuid PRIMARY KEY,
    event_id bigint NOT NULL UNIQUE,
    kind smallint NOT NULL CHECK (kind BETWEEN 1 AND 2),
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    actor_id uuid REFERENCES wecan.users ON DELETE CASCADE,
    subject_id uuid NOT NULL,
    created_at timestamptz NOT NULL,
    read_at timestamptz
);
CREATE INDEX notifications_list_idx ON wecan.notifications(user_id, created_at DESC, id DESC);
CREATE INDEX notifications_actor_idx ON wecan.notifications(actor_id);
CREATE INDEX notifications_subject_idx ON wecan.notifications(subject_id);
CREATE INDEX notifications_age_idx ON wecan.notifications(created_at);

-- Ends everything that links two people, inside the transaction of a block. A block holds lock_pair, and so do requests
-- and acceptances, so neither can slip past it. Later features extend this function with their own links.
CREATE FUNCTION wecan.end_contact(one uuid, other uuid, ended_at timestamptz)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    UPDATE wecan.connections
    SET status = CASE status WHEN 1 THEN 4 ELSE 6 END, closed_at = greatest(ended_at, created_at)
    WHERE low_id = least(one, other) AND high_id = greatest(one, other) AND status <= 2;
    DELETE FROM wecan.outbox_events
    WHERE (recipient_id = one AND actor_id = other) OR (recipient_id = other AND actor_id = one);
    DELETE FROM wecan.notifications
    WHERE (user_id = one AND actor_id = other) OR (user_id = other AND actor_id = one);
$$;
REVOKE ALL ON FUNCTION wecan.end_contact(uuid, uuid, timestamptz) FROM PUBLIC;

-- A trigger calls it, so no way of adding a block can forget to.
CREATE FUNCTION wecan.end_contact_on_block()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    PERFORM wecan.end_contact(NEW.blocker_id, NEW.blocked_id, NEW.created_at);
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.end_contact_on_block() FROM PUBLIC;
CREATE TRIGGER blocks_end_contact AFTER INSERT ON wecan.blocks
    FOR EACH ROW EXECUTE FUNCTION wecan.end_contact_on_block();

-- The introduction of a request can be reported by the person who received it.
ALTER TABLE wecan.reports DROP CONSTRAINT reports_target_type_check;
ALTER TABLE wecan.reports ADD CONSTRAINT reports_target_type_check CHECK (target_type BETWEEN 1 AND 2);

-- Who is responsible for a reported thing, and the text a report keeps. No row means that it does not exist for the
-- reporting person. Types: 1 profile, 2 connection request.
CREATE FUNCTION wecan.report_target(reporter uuid, target_type smallint, target_id uuid)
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
$$;
REVOKE ALL ON FUNCTION wecan.report_target(uuid, smallint, uuid) FROM PUBLIC;
COMMIT;

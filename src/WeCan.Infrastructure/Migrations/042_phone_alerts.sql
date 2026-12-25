-- Phone alerts: which phones a person is reached on, what they want to hear about, and the alerts that wait to be sent
-- (step D15, decision C24, decision record 0009).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- What a person switched off. No row means that everything is on. The phone itself asks for permission first.
CREATE TABLE wecan.notification_settings (
    user_id uuid PRIMARY KEY REFERENCES wecan.users ON DELETE CASCADE,
    messages boolean NOT NULL,
    requests boolean NOT NULL,
    invitations boolean NOT NULL,
    answers boolean NOT NULL,
    changes boolean NOT NULL,
    reminders boolean NOT NULL,
    updated_at timestamptz NOT NULL
);

-- One row for each installation of the app that an account uses. registration_id is what the push service calls this
-- installation. It belongs to one account at a time, so a phone never shows the alerts of the person who used it before.
-- session_id is the sign-in that registered it: once that ends, nothing is sent any more.
-- language: 1 English, 2 Nepali.
CREATE TABLE wecan.push_devices (
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    installation_id uuid NOT NULL,
    session_id uuid REFERENCES wecan.user_sessions ON DELETE SET NULL,
    registration_id text NOT NULL UNIQUE
        CHECK (length(registration_id) <= 512 AND registration_id ~ '^[!-~]+$'),
    language smallint NOT NULL CHECK (language BETWEEN 1 AND 2),
    registered_at timestamptz NOT NULL,
    PRIMARY KEY (user_id, installation_id)
);
CREATE INDEX push_devices_session_idx ON wecan.push_devices(session_id);
CREATE INDEX push_devices_age_idx ON wecan.push_devices(registered_at);

-- One alert that waits for one phone. It holds no text and goes with its notification, so what was read, taken back or
-- blocked in the meantime is never sent. next_at moves ahead while a server is sending it, so another one does not.
CREATE TABLE wecan.phone_alerts (
    notification_id uuid NOT NULL REFERENCES wecan.notifications ON DELETE CASCADE,
    user_id uuid NOT NULL,
    installation_id uuid NOT NULL,
    attempts smallint NOT NULL DEFAULT 0 CHECK (attempts >= 0),
    next_at timestamptz NOT NULL,
    PRIMARY KEY (notification_id, installation_id),
    FOREIGN KEY (user_id, installation_id) REFERENCES wecan.push_devices ON DELETE CASCADE
);
CREATE INDEX phone_alerts_next_idx ON wecan.phone_alerts(next_at);
CREATE INDEX phone_alerts_device_idx ON wecan.phone_alerts(user_id, installation_id);

-- Whether a sign-in still counts, for a role that may not read sessions. It asks what every request to the API asks.
CREATE FUNCTION wecan.is_signed_in(account uuid, session uuid, at timestamptz, idle interval)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (
        SELECT FROM wecan.user_sessions s
        JOIN wecan.openiddict_authorizations a ON a.id = s.authorization_id
        WHERE s.id = session AND s.user_id = account AND s.revoked_at IS NULL
          AND s.expires_at > at AND s.last_seen_at > at - idle AND a.status = 'valid')
$$;
REVOKE ALL ON FUNCTION wecan.is_signed_in(uuid, uuid, timestamptz, interval) FROM PUBLIC;
COMMIT;

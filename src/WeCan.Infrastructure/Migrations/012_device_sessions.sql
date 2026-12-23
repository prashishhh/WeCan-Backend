-- Device sessions for login step 2C. One user_sessions row per signed-in device, linked to the OpenIddict
-- authorization that holds its tokens by identifier only; no token material is copied. A session-selection row lets a
-- person who reached the five-device limit pick one device to sign out, once and within minutes.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- The table has had no writer until now. device_key waits for binding to an app installation key (decision 0003,
-- release blocker), so it becomes optional; the label is a coarse device kind shown when choosing a device to sign out.
ALTER TABLE wecan.user_sessions
    ALTER COLUMN device_key DROP NOT NULL,
    ADD COLUMN authorization_id uuid UNIQUE REFERENCES wecan.openiddict_authorizations ON DELETE SET NULL,
    ADD COLUMN device_label varchar(40) CHECK (length(btrim(device_label)) > 0);

-- Finds a session from the authorization in a token, and the live sessions of one account under its lock.
CREATE INDEX user_sessions_live_idx ON wecan.user_sessions(user_id, last_seen_at) WHERE revoked_at IS NULL;
-- Lets cleanup find sessions whose retention has ended.
CREATE INDEX user_sessions_retention_idx ON wecan.user_sessions(expires_at);

CREATE TABLE wecan.session_selections (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    token_hash bytea NOT NULL UNIQUE CHECK (length(token_hash) = 32),
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL CHECK (expires_at > created_at AND expires_at <= created_at + interval '10 minutes'),
    used_at timestamptz CHECK (used_at IS NULL OR used_at >= created_at)
);
CREATE INDEX session_selections_expiry_idx ON wecan.session_selections(expires_at);
COMMIT;

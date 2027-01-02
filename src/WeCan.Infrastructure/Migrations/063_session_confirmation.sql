-- Confirming who is using a signed-in device, without a second sign-in (decision 0003, note 17). A session remembers
-- when its person last proved who they are; created_at stays the real sign-in time.
BEGIN;
SET LOCAL lock_timeout = '5s';

ALTER TABLE wecan.user_sessions ADD COLUMN confirmed_at timestamptz;

-- One confirmation of one session: the value the app opens the sign-in page with, then the code the page returns to
-- the app. Both are stored only as keyed verifiers and work once. used_at is also set on a confirmation that a newer
-- one replaced. credential_stamp is the account's security stamp at the start, so a password reset ends it.
CREATE TABLE wecan.session_confirmations (
    id uuid PRIMARY KEY,
    session_id uuid NOT NULL REFERENCES wecan.user_sessions ON DELETE CASCADE,
    confirmation_verifier bytea NOT NULL UNIQUE CHECK (length(confirmation_verifier) = 32),
    credential_stamp text,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL CHECK (expires_at > created_at AND expires_at <= created_at + interval '10 minutes'),
    approved_at timestamptz CHECK (approved_at < expires_at),
    code_verifier bytea UNIQUE CHECK (length(code_verifier) = 32),
    code_challenge text CHECK (code_challenge ~ '^[A-Za-z0-9_-]{43}$'),
    code_expires_at timestamptz
        CHECK (code_expires_at > approved_at AND code_expires_at <= approved_at + interval '5 minutes'),
    used_at timestamptz,
    CHECK (num_nulls(approved_at, code_verifier, code_challenge, code_expires_at) IN (0, 4))
);
CREATE INDEX session_confirmations_session_idx ON wecan.session_confirmations(session_id);
CREATE INDEX session_confirmations_expiry_idx ON wecan.session_confirmations(expires_at);
COMMIT;

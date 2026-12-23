-- Password reset for step 3D. Reset codes reuse verification_challenges (purpose 2, recovery, bound to an account,
-- as migration 003 planned) and the per-destination send history of migration 005. This adds the single-use token
-- that a correct code buys, which sets the new password once.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- Only a keyed verifier of each token is stored. revoked_at is set when the token is used, replaced by a newer
-- one or ended by a completed reset; an unused token simply expires.
CREATE TABLE wecan.password_reset_tokens (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    token_verifier bytea NOT NULL UNIQUE CHECK (length(token_verifier) = 32),
    issued_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL
        CHECK (expires_at > issued_at AND expires_at <= issued_at + interval '10 minutes'),
    revoked_at timestamptz CHECK (revoked_at >= issued_at)
);
-- At most one live token per account: issuing a new one revokes the old one first.
CREATE UNIQUE INDEX password_reset_tokens_active_idx ON wecan.password_reset_tokens(user_id)
    WHERE revoked_at IS NULL;
CREATE INDEX password_reset_tokens_expiry_idx ON wecan.password_reset_tokens(expires_at);

-- The account's security stamp when the password was accepted for a device choice. Admitting the chosen device
-- checks it is unchanged, so a choice offered before a password reset cannot sign a device in after it. Nullable:
-- choices offered by binaries from before this migration last at most five minutes and carry none.
ALTER TABLE wecan.session_selections ADD COLUMN credential_stamp text;
COMMIT;

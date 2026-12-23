-- Deactivating an account at its holder's request (step 5B, registration requirements section 7).
--
-- A deactivated account (status 3) is hidden and every device is signed out, but nothing is removed: its username,
-- contacts, links and profile stay. Its holder brings it back by signing in and choosing to reactivate it; signing in
-- alone never does. deactivated_at records when it was deactivated, and only a deactivated account has one.
BEGIN;
SET LOCAL lock_timeout = '5s';
LOCK TABLE wecan.users IN SHARE ROW EXCLUSIVE MODE;

ALTER TABLE wecan.users
    ADD COLUMN deactivated_at timestamptz,
    ADD CONSTRAINT users_deactivation CHECK ((status = 3) = (deactivated_at IS NOT NULL));

-- The choice to reactivate, offered on the sign-in page after a correct sign-in. Single use, five minutes. Only a
-- hash of the random token is stored, with the account's security stamp when the password was accepted, so a password
-- reset in between voids the choice.
CREATE TABLE wecan.reactivation_choices (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    token_hash bytea NOT NULL UNIQUE CHECK (length(token_hash) = 32),
    credential_stamp text,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL
        CHECK (expires_at > created_at AND expires_at <= created_at + interval '5 minutes'),
    used_at timestamptz CHECK (used_at >= created_at)
);
CREATE INDEX reactivation_choices_expiry_idx ON wecan.reactivation_choices(expires_at);
CREATE INDEX reactivation_choices_user_idx ON wecan.reactivation_choices(user_id);
COMMIT;

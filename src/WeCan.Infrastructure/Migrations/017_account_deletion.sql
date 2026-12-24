-- Deleting an account at its holder's request (step 5A, registration requirements section 7).
--
-- A request moves the account to PendingDeletion (status 4) with the time it completes, signs out every device and
-- hides the account. The holder can cancel within 30 days by signing in and choosing to keep it; signing in alone
-- never cancels. When the window closes the account becomes Deleted (status 5): its row keeps only its identifier,
-- status and dates, so security events and consent history stay attached to an identifier that leads to no person.
-- The email address and phone number are released and the username is held for 90 more days.
BEGIN;
SET LOCAL lock_timeout = '5s';
LOCK TABLE wecan.users IN SHARE ROW EXCLUSIVE MODE;

ALTER TABLE wecan.users
    ADD COLUMN deletion_requested_at timestamptz,
    ADD COLUMN deletion_due_at timestamptz,
    ADD COLUMN deleted_at timestamptz,
    -- A pending deletion always knows when it was asked for and when it completes, exactly 30 days (720 hours, so no
    -- daylight saving change in the server's time zone can move it) later.
    ADD CONSTRAINT users_deletion_schedule CHECK (
        (status = 4) = (deletion_due_at IS NOT NULL)
        AND (deletion_requested_at IS NULL) = (deletion_due_at IS NULL)
        AND (deletion_due_at IS NULL OR deletion_due_at = deletion_requested_at + interval '720 hours')),
    -- A deleted account holds no contact, credential, name or external identifier.
    ADD CONSTRAINT users_deleted_is_empty CHECK (
        (status = 5) = (deleted_at IS NOT NULL)
        AND (status <> 5 OR num_nonnulls(username, normalized_username, email, normalized_email, phone_number,
                                         password_hash, display_name, issuer, subject) = 0));

CREATE INDEX users_deletion_due_idx ON wecan.users(deletion_due_at) WHERE status = 4;

-- Every account needs a username or a legacy identity, except a deleted one, which keeps neither.
DO $$
DECLARE
    name text;
BEGIN
    SELECT conname INTO STRICT name FROM pg_constraint
    WHERE conrelid = 'wecan.users'::regclass AND contype = 'c'
      AND pg_get_constraintdef(oid) = 'CHECK (((issuer IS NOT NULL) OR (username IS NOT NULL)))';
    EXECUTE format('ALTER TABLE wecan.users DROP CONSTRAINT %I', name);
END $$;
ALTER TABLE wecan.users ADD CONSTRAINT users_identifier_present
    CHECK (issuer IS NOT NULL OR username IS NOT NULL OR status = 5);

-- Unchanged from migration 004, except that completing a deletion may clear the username and the legacy name copy.
CREATE OR REPLACE FUNCTION wecan.mirror_legacy_account() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.is_suspended IS DISTINCT FROM OLD.is_suspended AND NEW.status = OLD.status THEN
        RAISE EXCEPTION 'Update account status instead' USING ERRCODE = '23514';
    END IF;
    NEW.is_suspended := NEW.status <> 1;
    IF NEW.status = 5 THEN
        RETURN NEW;
    END IF;
    IF NEW.display_name IS DISTINCT FROM OLD.display_name AND NOT EXISTS (
        SELECT FROM wecan.user_profiles p WHERE p.user_id = NEW.id AND p.display_name = NEW.display_name
    ) THEN
        RAISE EXCEPTION 'Update the profile instead' USING ERRCODE = '23514';
    END IF;
    IF OLD.username IS NOT NULL AND NEW.username IS NULL THEN
        RAISE EXCEPTION 'Cannot clear an assigned username' USING ERRCODE = '23514';
    END IF;
    RETURN NEW;
END $$;

-- A deleted account never comes back.
CREATE FUNCTION wecan.keep_deleted_account() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.status = 5 THEN
        RAISE EXCEPTION 'A deleted account cannot change' USING ERRCODE = '23514';
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER keep_deleted_account BEFORE UPDATE ON wecan.users
    FOR EACH ROW EXECUTE FUNCTION wecan.keep_deleted_account();

-- The choice to cancel a pending deletion, offered on the sign-in page after a correct sign-in. Single use, five
-- minutes. Only a hash of the random token is stored, with the account's security stamp when the password was
-- accepted, so a password reset in between voids the choice.
CREATE TABLE wecan.deletion_cancellations (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    token_hash bytea NOT NULL UNIQUE CHECK (length(token_hash) = 32),
    credential_stamp text,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL
        CHECK (expires_at > created_at AND expires_at <= created_at + interval '5 minutes'),
    used_at timestamptz CHECK (used_at >= created_at)
);
CREATE INDEX deletion_cancellations_expiry_idx ON wecan.deletion_cancellations(expires_at);
CREATE INDEX deletion_cancellations_user_idx ON wecan.deletion_cancellations(user_id);

-- Apple's refresh token for each Apple ID that signed in, encrypted by the server (AES-256-GCM), so the server can
-- revoke WeCan's access when the account is deleted, as Apple requires (TN3194). Keyed by Apple's subject rather than
-- by account: a new person's token is kept from the provider sign-in until sign-up links the identity. Tokens of
-- identities that never became linked are removed by cleanup.
CREATE TABLE wecan.apple_refresh_tokens (
    provider_key text COLLATE "C" PRIMARY KEY CHECK (length(provider_key) BETWEEN 1 AND 255),
    token_ciphertext bytea NOT NULL CHECK (length(token_ciphertext) BETWEEN 29 AND 4096),
    updated_at timestamptz NOT NULL
);
CREATE INDEX apple_refresh_tokens_updated_idx ON wecan.apple_refresh_tokens(updated_at);
COMMIT;

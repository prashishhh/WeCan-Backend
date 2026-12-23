-- Google sign-in for step 4A, built so that Apple (step 4B) adds no new tables. A provider identity is the pair of
-- provider name and the provider's stable subject identifier, the same pair user_logins (migration 002) stores.
-- Email addresses never link accounts: only that pair does.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- A Google or Apple draft has no address to send codes to. Its identity is the provider pair instead, and it is
-- verified from the start, because the provider has already authenticated the person. provider_email holds the
-- provider's address only when the provider marked it verified; Apple may send none at all.
ALTER TABLE wecan.pending_registrations
    ALTER COLUMN destination DROP NOT NULL,
    ADD COLUMN login_provider text COLLATE "C" CHECK (login_provider IN ('Google', 'Apple')),
    ADD COLUMN provider_key text COLLATE "C" CHECK (length(provider_key) BETWEEN 1 AND 255),
    ADD COLUMN provider_email text CHECK (length(provider_email) BETWEEN 3 AND 256),
    ADD CONSTRAINT pending_registrations_identity_check CHECK (
        (method IN (1, 2) AND destination IS NOT NULL
            AND num_nonnulls(login_provider, provider_key, provider_email) = 0)
        OR (method = 3 AND login_provider = 'Google' AND provider_key IS NOT NULL AND destination IS NULL
            AND verified_at IS NOT NULL)
        OR (method = 4 AND login_provider = 'Apple' AND provider_key IS NOT NULL AND destination IS NULL
            AND verified_at IS NOT NULL));
-- One draft per provider identity, so returning to sign-up resumes it instead of starting a second one.
CREATE UNIQUE INDEX pending_registrations_provider_idx ON wecan.pending_registrations(login_provider, provider_key)
    WHERE provider_key IS NOT NULL;

-- The result of a completed provider sign-in, carried from the provider's callback back to the authorization
-- request that started it. The browser holds the random ticket in a short-lived cookie; only a keyed verifier is
-- stored. request_binding is a hash of the authorization request, so a ticket works only for that request, once.
CREATE TABLE wecan.external_sign_in_tickets (
    id uuid PRIMARY KEY,
    ticket_verifier bytea NOT NULL UNIQUE CHECK (length(ticket_verifier) = 32),
    request_binding bytea NOT NULL CHECK (length(request_binding) = 32),
    login_provider text COLLATE "C" NOT NULL CHECK (login_provider IN ('Google', 'Apple')),
    provider_key text COLLATE "C" NOT NULL CHECK (length(provider_key) BETWEEN 1 AND 255),
    email text CHECK (length(email) BETWEEN 3 AND 256),
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL
        CHECK (expires_at > created_at AND expires_at <= created_at + interval '5 minutes'),
    used_at timestamptz CHECK (used_at >= created_at)
);
CREATE INDEX external_sign_in_tickets_expiry_idx ON wecan.external_sign_in_tickets(expires_at);

-- A one-time code that hands a provider sign-up over to the app, which exchanges it for a registration token.
-- The code travels in the redirect to the app, so it is bound to the authorization request's PKCE challenge: only
-- the app that holds the matching verifier can redeem it. Only a keyed verifier of the code is stored.
CREATE TABLE wecan.registration_handoffs (
    id uuid PRIMARY KEY,
    pending_registration_id uuid NOT NULL REFERENCES wecan.pending_registrations ON DELETE CASCADE,
    code_verifier bytea NOT NULL UNIQUE CHECK (length(code_verifier) = 32),
    code_challenge text COLLATE "C" NOT NULL CHECK (code_challenge ~ '^[A-Za-z0-9_-]{43}$'),
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL
        CHECK (expires_at > created_at AND expires_at <= created_at + interval '2 minutes'),
    used_at timestamptz CHECK (used_at >= created_at)
);
CREATE INDEX registration_handoffs_expiry_idx ON wecan.registration_handoffs(expires_at);
CREATE INDEX registration_handoffs_draft_idx ON wecan.registration_handoffs(pending_registration_id);

-- Removes the expired draft of one provider identity, so a new one can take its place under the unique index
-- before the cleanup job runs. A draft that is live at the caller's checked time is never removed; it is resumed
-- instead. The function removes nothing else, so the sign-in role needs no DELETE privilege on drafts.
CREATE FUNCTION wecan.remove_expired_provider_draft(provider text, provider_identity text, checked_at timestamptz)
RETURNS boolean
LANGUAGE sql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    WITH removed AS (
        DELETE FROM wecan.pending_registrations
        WHERE login_provider = provider AND provider_key = provider_identity AND expires_at <= checked_at
        RETURNING id
    )
    SELECT EXISTS (SELECT FROM removed)
$$;

REVOKE ALL ON FUNCTION wecan.remove_expired_provider_draft(text, text, timestamptz) FROM PUBLIC;
COMMIT;

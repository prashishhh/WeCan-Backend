BEGIN;

-- Opaque bearer credentials for continuing one verified draft. Only a keyed verifier of each token is stored.
-- At most one unrevoked token per draft: issuing a new one revokes the previous one in the same transaction.
CREATE TABLE wecan.registration_tokens (
    id uuid PRIMARY KEY,
    pending_registration_id uuid NOT NULL REFERENCES wecan.pending_registrations ON DELETE CASCADE,
    token_verifier bytea NOT NULL UNIQUE CHECK (length(token_verifier) = 32),
    issued_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL
        CHECK (expires_at > issued_at AND expires_at <= issued_at + interval '30 minutes'),
    revoked_at timestamptz CHECK (revoked_at >= issued_at)
);
CREATE UNIQUE INDEX registration_tokens_active_idx ON wecan.registration_tokens(pending_registration_id)
    WHERE revoked_at IS NULL;
CREATE INDEX registration_tokens_expiry_idx ON wecan.registration_tokens(expires_at);

-- Finds an earlier verified draft for the same destination when a person verifies again to resume.
CREATE INDEX verification_challenges_destination_idx ON wecan.verification_challenges(destination_key)
    WHERE pending_registration_id IS NOT NULL;

-- Accepted sends remembered by Idempotency-Key, so a retried request replays the first response.
-- Holds keyed verifiers and the public response values only, never request bodies or codes.
-- A row without registration_id is a claim whose request is still running.
CREATE TABLE wecan.registration_idempotency (
    key_verifier bytea PRIMARY KEY CHECK (length(key_verifier) = 32),
    request_fingerprint bytea NOT NULL CHECK (length(request_fingerprint) = 32),
    claimed_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL CHECK (expires_at = claimed_at + interval '24 hours'),
    registration_id uuid,
    masked_destination text CHECK (length(masked_destination) BETWEEN 1 AND 256),
    code_expires_at timestamptz,
    resend_available_at timestamptz,
    CHECK (num_nulls(registration_id, masked_destination, code_expires_at, resend_available_at) IN (0, 4))
);
CREATE INDEX registration_idempotency_expiry_idx ON wecan.registration_idempotency(expires_at);
COMMIT;

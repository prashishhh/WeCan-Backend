BEGIN;

-- One row per verification code sent. Kept apart from drafts so quotas survive draft cleanup.
-- destination_key is a keyed verifier of the case-insensitive destination, never the address itself.
CREATE TABLE wecan.verification_sends (
    id uuid PRIMARY KEY,
    destination_key bytea NOT NULL CHECK (length(destination_key) = 32),
    sent_at timestamptz NOT NULL
);
CREATE INDEX verification_sends_destination_idx ON wecan.verification_sends(destination_key, sent_at DESC);
CREATE INDEX verification_sends_retention_idx ON wecan.verification_sends(sent_at);
COMMIT;

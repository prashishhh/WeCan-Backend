BEGIN;

CREATE TABLE wecan.username_holds (
    username varchar(30) COLLATE "C" PRIMARY KEY CHECK (username = lower(username)),
    release_at timestamptz NOT NULL
);
CREATE INDEX username_holds_release_idx ON wecan.username_holds(release_at);

-- No password or raw bearer credential belongs in a draft.
CREATE TABLE wecan.pending_registrations (
    id uuid PRIMARY KEY,
    method smallint NOT NULL CHECK (method BETWEEN 1 AND 4),
    destination text NOT NULL CHECK (length(destination) BETWEEN 1 AND 256),
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL CHECK (expires_at = created_at + interval '24 hours'),
    verified_at timestamptz CHECK (verified_at >= created_at AND verified_at < expires_at),
    full_name text,
    display_name text,
    date_of_birth date,
    username varchar(30),
    CHECK (verified_at IS NOT NULL OR num_nonnulls(full_name, display_name, date_of_birth, username) = 0)
);
CREATE INDEX pending_registrations_expiry_idx ON wecan.pending_registrations(expires_at);

CREATE TABLE wecan.verification_challenges (
    id uuid PRIMARY KEY,
    pending_registration_id uuid REFERENCES wecan.pending_registrations ON DELETE CASCADE,
    user_id uuid REFERENCES wecan.users ON DELETE CASCADE,
    purpose smallint NOT NULL CHECK (purpose BETWEEN 1 AND 3),
    destination_key bytea NOT NULL,
    code_verifier bytea NOT NULL,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL CHECK (expires_at > created_at),
    failed_attempts smallint NOT NULL DEFAULT 0 CHECK (failed_attempts >= 0),
    invalidated_at timestamptz,
    CHECK (num_nonnulls(pending_registration_id, user_id) = 1),
    CHECK ((purpose = 1) = (pending_registration_id IS NOT NULL))
);
CREATE INDEX verification_challenges_expiry_idx ON wecan.verification_challenges(expires_at);
CREATE INDEX verification_challenges_draft_idx ON wecan.verification_challenges(pending_registration_id, purpose)
    WHERE pending_registration_id IS NOT NULL;
CREATE INDEX verification_challenges_user_idx ON wecan.verification_challenges(user_id, purpose)
    WHERE user_id IS NOT NULL;

CREATE TABLE wecan.user_sessions (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    device_key bytea NOT NULL,
    created_at timestamptz NOT NULL,
    last_seen_at timestamptz NOT NULL CHECK (last_seen_at >= created_at),
    expires_at timestamptz NOT NULL CHECK (expires_at > created_at),
    revoked_at timestamptz,
    UNIQUE (user_id, id)
);
CREATE INDEX user_sessions_expiry_idx ON wecan.user_sessions(user_id, expires_at) WHERE revoked_at IS NULL;

CREATE TABLE wecan.consent_documents (
    id uuid PRIMARY KEY,
    document_type text NOT NULL,
    version text NOT NULL,
    document_url text NOT NULL,
    published_at timestamptz NOT NULL,
    is_material boolean NOT NULL,
    UNIQUE (document_type, version)
);
CREATE TABLE wecan.user_consents (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE RESTRICT,
    consent_document_id uuid NOT NULL REFERENCES wecan.consent_documents ON DELETE RESTRICT,
    action smallint NOT NULL CHECK (action BETWEEN 1 AND 4),
    recorded_at timestamptz NOT NULL
);
CREATE INDEX user_consents_history_idx ON wecan.user_consents(user_id, consent_document_id, recorded_at DESC);

CREATE TABLE wecan.user_security_events (
    id uuid PRIMARY KEY,
    user_id uuid REFERENCES wecan.users ON DELETE SET NULL,
    session_id uuid,
    event_type text NOT NULL,
    created_at timestamptz NOT NULL,
    CHECK (session_id IS NULL OR user_id IS NOT NULL),
    FOREIGN KEY (user_id, session_id) REFERENCES wecan.user_sessions(user_id, id) ON DELETE RESTRICT
);
CREATE INDEX user_security_events_history_idx ON wecan.user_security_events(user_id, created_at DESC);
CREATE INDEX user_security_events_retention_idx ON wecan.user_security_events(created_at);
COMMIT;

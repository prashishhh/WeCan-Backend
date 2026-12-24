-- Staff accounts (step D10, decision 0006): the team's own accounts and sign-in, apart from the people who use the app,
-- and the record of what staff do.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- role: 1 staff, 2 manager. status: 1 invited, 2 active, 3 closed.
-- password_hash comes from ASP.NET Core Identity. authenticator_secret is encrypted by the API, bound to the account.
-- authenticator_step is the time step of the last accepted code, so no code works twice.
-- app_user_id is the person's own WeCan account, when they have one. It keeps cases about themselves or a connection
-- away from them (requirements section 19).
CREATE TABLE wecan.staff_accounts (
    id uuid PRIMARY KEY,
    email varchar(254) NOT NULL CHECK (email = btrim(email) AND email LIKE '_%@_%'),
    normalized_email varchar(254) COLLATE "C" NOT NULL CHECK (normalized_email = upper(email)),
    name text NOT NULL CHECK (name ~ '[^[:space:]]' AND length(name) <= 80),
    role smallint NOT NULL CHECK (role BETWEEN 1 AND 2),
    status smallint NOT NULL DEFAULT 1 CHECK (status BETWEEN 1 AND 3),
    app_user_id uuid REFERENCES wecan.users ON DELETE RESTRICT,
    password_hash text,
    authenticator_secret bytea,
    authenticator_step bigint,
    created_at timestamptz NOT NULL,
    set_up_at timestamptz CHECK (set_up_at >= created_at),
    closed_at timestamptz CHECK (closed_at >= created_at),
    CHECK ((status = 2) = (password_hash IS NOT NULL)),
    CHECK ((status = 2) = (authenticator_secret IS NOT NULL)),
    CHECK ((status = 3) = (closed_at IS NOT NULL)),
    CHECK (status <> 2 OR set_up_at IS NOT NULL)
);
-- A closed account frees its address, so a person who returns gets a new account and the old record stays as it was.
CREATE UNIQUE INDEX staff_accounts_email_key ON wecan.staff_accounts(normalized_email) WHERE status <> 3;
CREATE UNIQUE INDEX staff_accounts_app_user_key ON wecan.staff_accounts(app_user_id) WHERE status <> 3;

-- An invitation link, stored as a keyed verifier. The secret for the authenticator app is made when the link is first
-- opened and moves to the account when the invitation is used. At most one invitation of an account works.
CREATE TABLE wecan.staff_invitations (
    id uuid PRIMARY KEY,
    staff_id uuid NOT NULL REFERENCES wecan.staff_accounts ON DELETE CASCADE,
    token_verifier bytea NOT NULL UNIQUE CHECK (octet_length(token_verifier) = 32),
    authenticator_secret bytea,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL CHECK (expires_at > created_at),
    ended_at timestamptz CHECK (ended_at >= created_at),
    CHECK (ended_at IS NULL OR authenticator_secret IS NULL)
);
CREATE UNIQUE INDEX staff_invitations_open_key ON wecan.staff_invitations(staff_id) WHERE ended_at IS NULL;

-- A signed-in browser, stored as a keyed verifier of its bearer. confirmed_at is when a code from the authenticator app
-- was last given.
CREATE TABLE wecan.staff_sessions (
    id uuid PRIMARY KEY,
    staff_id uuid NOT NULL REFERENCES wecan.staff_accounts ON DELETE CASCADE,
    token_verifier bytea NOT NULL UNIQUE CHECK (octet_length(token_verifier) = 32),
    created_at timestamptz NOT NULL,
    last_used_at timestamptz NOT NULL CHECK (last_used_at >= created_at),
    confirmed_at timestamptz NOT NULL CHECK (confirmed_at >= created_at),
    expires_at timestamptz NOT NULL CHECK (expires_at > created_at AND expires_at <= created_at + interval '8 hours'),
    ended_at timestamptz CHECK (ended_at >= created_at)
);
CREATE INDEX staff_sessions_open_idx ON wecan.staff_sessions(staff_id) WHERE ended_at IS NULL;
CREATE INDEX staff_sessions_expiry_idx ON wecan.staff_sessions(expires_at);

-- What staff did: who, when, to whom and why. kind: 1 invited, 2 sign-in reset, 3 account closed, 4 set up, 5 signed in.
-- staff_id is null only for a manager created by the server command, which no signed-in person runs.
CREATE TABLE wecan.staff_actions (
    id uuid PRIMARY KEY,
    staff_id uuid REFERENCES wecan.staff_accounts ON DELETE RESTRICT,
    kind smallint NOT NULL CHECK (kind BETWEEN 1 AND 5),
    subject_staff_id uuid REFERENCES wecan.staff_accounts ON DELETE RESTRICT,
    reason text CHECK (reason ~ '[^[:space:]]' AND length(reason) <= 500),
    created_at timestamptz NOT NULL,
    CHECK (staff_id IS NOT NULL OR kind IN (1, 2)),
    CHECK ((kind IN (1, 2, 3)) = (subject_staff_id IS NOT NULL)),
    CHECK (kind NOT IN (1, 2, 3) OR reason IS NOT NULL)
);
CREATE INDEX staff_actions_staff_idx ON wecan.staff_actions(staff_id, created_at);

-- The record cannot be changed or emptied, not even by the owner of the table without first removing this guard.
CREATE FUNCTION wecan.refuse_staff_action_change()
RETURNS trigger
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    RAISE EXCEPTION 'Staff actions cannot be changed' USING ERRCODE = '23514';
END $$;
REVOKE ALL ON FUNCTION wecan.refuse_staff_action_change() FROM PUBLIC;
CREATE TRIGGER staff_actions_unchangeable BEFORE UPDATE OR DELETE ON wecan.staff_actions
    FOR EACH ROW EXECUTE FUNCTION wecan.refuse_staff_action_change();
CREATE TRIGGER staff_actions_kept BEFORE TRUNCATE ON wecan.staff_actions
    FOR EACH STATEMENT EXECUTE FUNCTION wecan.refuse_staff_action_change();

COMMIT;

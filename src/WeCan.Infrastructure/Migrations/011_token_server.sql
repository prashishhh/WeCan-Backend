-- Storage for the OpenIddict authorization server (decision 0003): registered clients, scopes, user
-- authorizations (one per signed-in device) and token entries. Columns follow OpenIddict 7.x entities with Guid keys,
-- renamed to snake_case. A token entry lets the server revoke a token and detect reuse; the token itself is signed or
-- encrypted with keys that never reach the database.
BEGIN;
SET LOCAL lock_timeout = '5s';

CREATE TABLE wecan.openiddict_applications (
    id uuid PRIMARY KEY,
    application_type varchar(50),
    client_id varchar(100) NOT NULL UNIQUE,
    client_secret text,
    client_type varchar(50),
    concurrency_token varchar(50),
    consent_type varchar(50),
    display_name text,
    display_names text,
    json_web_key_set text,
    permissions text,
    post_logout_redirect_uris text,
    properties text,
    redirect_uris text,
    requirements text,
    settings text,
    -- WeCan registers only public clients. A secret would be distributable with the app and therefore worthless.
    CHECK (client_type = 'public' AND client_secret IS NULL)
);

CREATE TABLE wecan.openiddict_scopes (
    id uuid PRIMARY KEY,
    concurrency_token varchar(50),
    description text,
    descriptions text,
    display_name text,
    display_names text,
    name varchar(200) NOT NULL UNIQUE,
    properties text,
    resources text
);

CREATE TABLE wecan.openiddict_authorizations (
    id uuid PRIMARY KEY,
    application_id uuid REFERENCES wecan.openiddict_applications ON DELETE CASCADE,
    concurrency_token varchar(50),
    creation_date timestamptz,
    properties text,
    scopes text,
    status varchar(50),
    subject varchar(400),
    type varchar(50)
);
CREATE INDEX openiddict_authorizations_lookup_idx
    ON wecan.openiddict_authorizations(application_id, status, subject, type);

CREATE TABLE wecan.openiddict_tokens (
    id uuid PRIMARY KEY,
    application_id uuid REFERENCES wecan.openiddict_applications ON DELETE CASCADE,
    authorization_id uuid REFERENCES wecan.openiddict_authorizations ON DELETE CASCADE,
    concurrency_token varchar(50),
    creation_date timestamptz,
    expiration_date timestamptz,
    payload text,
    properties text,
    redemption_date timestamptz,
    reference_id varchar(100) UNIQUE,
    status varchar(50),
    subject varchar(400),
    type varchar(150)
);
CREATE INDEX openiddict_tokens_lookup_idx ON wecan.openiddict_tokens(application_id, status, subject, type);
CREATE INDEX openiddict_tokens_authorization_idx ON wecan.openiddict_tokens(authorization_id);
CREATE INDEX openiddict_tokens_expiration_idx ON wecan.openiddict_tokens(expiration_date);

COMMIT;

-- Fitness band, step 1: the two permissions a band needs, the connected band, and one way to delete everything about it.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- A permission that a person has given and not withdrawn. The history of the decisions is in user_consents.
-- kind: 1 health data (document type health_data), 2 collection from a band (document type band_collection).
CREATE TABLE wecan.band_permissions (
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    kind smallint NOT NULL CHECK (kind BETWEEN 1 AND 2),
    consent_document_id uuid NOT NULL REFERENCES wecan.consent_documents ON DELETE RESTRICT,
    given_at timestamptz NOT NULL,
    PRIMARY KEY (user_id, kind)
);

-- The band of a person, one at a time. The app chooses connection_id for each pairing. No address or serial number of
-- the hardware is kept.
CREATE TABLE wecan.band_connections (
    user_id uuid PRIMARY KEY REFERENCES wecan.users ON DELETE CASCADE,
    connection_id uuid NOT NULL,
    model text NOT NULL CHECK (model ~ '^[a-z0-9]{1,20}$'),
    firmware_version text CHECK (firmware_version ~ '^[A-Za-z0-9._-]{1,40}$'),
    connected_at timestamptz NOT NULL
);

-- Deletes everything a band brought and everything about it. The person's own request and the completion of an account
-- deletion both use it, so a later table is added in this one place. Its name starts with band_, which is how the tests
-- find a table that was forgotten here.
CREATE FUNCTION wecan.delete_band_data(account uuid)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    DELETE FROM wecan.band_connections WHERE user_id = account;
    DELETE FROM wecan.band_permissions WHERE user_id = account;
$$;
REVOKE ALL ON FUNCTION wecan.delete_band_data(uuid) FROM PUBLIC;

COMMIT;

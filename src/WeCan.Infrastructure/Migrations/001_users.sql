BEGIN;
CREATE SCHEMA wecan;
CREATE TABLE wecan.users (
    id uuid PRIMARY KEY CHECK (id <> '00000000-0000-0000-0000-000000000000'),
    issuer text COLLATE "C" NOT NULL CHECK (length(issuer) BETWEEN 1 AND 512),
    subject text COLLATE "C" NOT NULL CHECK (length(subject) BETWEEN 1 AND 255),
    display_name text NOT NULL CHECK (length(display_name) BETWEEN 1 AND 120 AND display_name ~ '[^[:space:]]'),
    is_suspended boolean NOT NULL DEFAULT false,
    UNIQUE (issuer, subject)
);
COMMIT;

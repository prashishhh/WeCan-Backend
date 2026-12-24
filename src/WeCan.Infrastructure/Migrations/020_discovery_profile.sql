-- The Discovery profile (step D1, Discovery requirements section 4) and the lists its answers are chosen from.
--
-- A profile starts hidden. visible_since is set only when its holder turns visibility on, and cleared when they turn it
-- off or their account stops being active. The birth date stays in user_profiles: no copy and no calculated age is
-- stored here. No table holds a person's position, only the area they chose.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- Provinces (1), districts (2) and the local levels people choose from: metropolitan city (3), sub-metropolitan
-- city (4), municipality (5) and rural municipality (6). The centre of a local level serves rounded distances between
-- two areas in a later step. It is never sent to the app.
CREATE TABLE wecan.areas (
    code text COLLATE "C" PRIMARY KEY CHECK (code ~ '^[a-z0-9]+(-[a-z0-9]+)*$' AND length(code) <= 60),
    kind smallint NOT NULL CHECK (kind BETWEEN 1 AND 6),
    parent_code text COLLATE "C" REFERENCES wecan.areas ON DELETE RESTRICT,
    country_code char(2) NOT NULL DEFAULT 'NP' CHECK (country_code ~ '^[A-Z]{2}$'),
    name_en text NOT NULL CHECK (name_en ~ '[^[:space:]]'),
    name_ne text NOT NULL CHECK (name_ne ~ '[^[:space:]]'),
    latitude numeric(6, 3) CHECK (latitude BETWEEN -90 AND 90),
    longitude numeric(6, 3) CHECK (longitude BETWEEN -180 AND 180),
    is_active boolean NOT NULL DEFAULT true,
    CHECK ((kind = 1) = (parent_code IS NULL)),
    CHECK (kind < 3 OR (latitude IS NOT NULL AND longitude IS NOT NULL))
);
CREATE INDEX areas_parent_idx ON wecan.areas(parent_code);

CREATE TABLE wecan.interests (
    code text COLLATE "C" PRIMARY KEY CHECK (code ~ '^[a-z0-9]+(-[a-z0-9]+)*$' AND length(code) <= 60),
    name_en text NOT NULL UNIQUE CHECK (name_en ~ '[^[:space:]]'),
    name_ne text NOT NULL UNIQUE CHECK (name_ne ~ '[^[:space:]]'),
    is_active boolean NOT NULL DEFAULT true
);

CREATE TABLE wecan.languages (
    code text COLLATE "C" PRIMARY KEY CHECK (code ~ '^[a-z0-9]+(-[a-z0-9]+)*$' AND length(code) <= 60),
    name_en text NOT NULL UNIQUE CHECK (name_en ~ '[^[:space:]]'),
    name_ne text NOT NULL UNIQUE CHECK (name_ne ~ '[^[:space:]]'),
    is_active boolean NOT NULL DEFAULT true
);

-- Unfinished answers are kept, so every answer may be empty while the profile is hidden. The checks are the last line
-- of defence for the rules the API applies: a visible profile has an area, a bio and the consent it was shown under.
CREATE TABLE wecan.discovery_profiles (
    user_id uuid PRIMARY KEY REFERENCES wecan.users ON DELETE CASCADE,
    area_code text COLLATE "C" REFERENCES wecan.areas ON DELETE RESTRICT,
    bio text CHECK (bio ~ '[^[:space:]]' AND length(bio) <= 1000),
    show_age boolean NOT NULL DEFAULT false,
    visible_since timestamptz,
    consent_document_id uuid REFERENCES wecan.consent_documents ON DELETE RESTRICT,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL CHECK (updated_at >= created_at),
    CHECK ((visible_since IS NULL) = (consent_document_id IS NULL)),
    CHECK (visible_since IS NULL OR (area_code IS NOT NULL AND bio IS NOT NULL))
);
CREATE INDEX discovery_profiles_area_idx ON wecan.discovery_profiles(area_code);

-- 1 friendship, 2 socializing, 3 activities, 4 study, 5 fitness, 6 exploration, 7 professional networking.
CREATE TABLE wecan.user_intents (
    user_id uuid NOT NULL REFERENCES wecan.discovery_profiles ON DELETE CASCADE,
    intent smallint NOT NULL CHECK (intent BETWEEN 1 AND 7),
    PRIMARY KEY (user_id, intent)
);
CREATE TABLE wecan.user_interests (
    user_id uuid NOT NULL REFERENCES wecan.discovery_profiles ON DELETE CASCADE,
    interest_code text COLLATE "C" NOT NULL REFERENCES wecan.interests ON DELETE RESTRICT,
    PRIMARY KEY (user_id, interest_code)
);
CREATE INDEX user_interests_interest_idx ON wecan.user_interests(interest_code);
CREATE TABLE wecan.user_languages (
    user_id uuid NOT NULL REFERENCES wecan.discovery_profiles ON DELETE CASCADE,
    language_code text COLLATE "C" NOT NULL REFERENCES wecan.languages ON DELETE RESTRICT,
    PRIMARY KEY (user_id, language_code)
);
CREATE INDEX user_languages_language_idx ON wecan.user_languages(language_code);

-- The local levels with the names of their district and province. A centre cannot be read through this view.
CREATE VIEW wecan.area_choices WITH (security_barrier = true) AS
SELECT a.code, a.kind, a.name_en, a.name_ne, d.name_en AS district_en, d.name_ne AS district_ne,
       p.name_en AS province_en, p.name_ne AS province_ne, a.is_active
FROM wecan.areas a
JOIN wecan.areas d ON d.code = a.parent_code
JOIN wecan.areas p ON p.code = d.parent_code
WHERE a.kind >= 3;

-- Brings a name and a search text to one form: lowercase, without spaces, dashes and joiners, and with the Nepali
-- letters that are often written for each other made equal.
CREATE FUNCTION wecan.fold_area_name(name text)
RETURNS text
LANGUAGE sql IMMUTABLE STRICT
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT translate(lower(normalize(name, NFC)),
                     U&'\0901\0935\0940\0942\0908\090A\0936\0937 -\2013\200C\200D',
                     U&'\0902\092C\093F\0941\0907\0909\0938\0938')
$$;
REVOKE ALL ON FUNCTION wecan.fold_area_name(text) FROM PUBLIC;

-- Whether an account may use Discovery: active, with a recorded birth date, and 18 or over by the UTC date. Callers
-- learn only the answer, never the birth date.
CREATE FUNCTION wecan.can_use_discovery(account uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (
        SELECT FROM wecan.users u JOIN wecan.user_profiles p ON p.user_id = u.id
        WHERE u.id = account AND u.status = 1 AND isfinite(p.date_of_birth)
          AND p.date_of_birth <= (statement_timestamp() AT TIME ZONE 'UTC')::date - interval '18 years')
$$;
REVOKE ALL ON FUNCTION wecan.can_use_discovery(uuid) FROM PUBLIC;

-- The same answer for a write. The account row stays share-locked until the caller's transaction ends, so an account
-- cannot be deactivated, suspended or scheduled for deletion between the check and the write.
CREATE FUNCTION wecan.lock_discovery_account(account uuid)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    PERFORM FROM wecan.users WHERE id = account FOR SHARE;
    RETURN wecan.can_use_discovery(account);
END $$;
REVOKE ALL ON FUNCTION wecan.lock_discovery_account(uuid) FROM PUBLIC;

COMMIT;

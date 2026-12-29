-- Fitness band, step 2: steps and heart rate, and when readings last arrived.
BEGIN;
SET LOCAL lock_timeout = '5s';

ALTER TABLE wecan.band_connections ADD COLUMN last_saved_at timestamptz;

-- What a person walked in a quarter of an hour. A quarter without steps has no row.
CREATE TABLE wecan.band_steps (
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    starts_at timestamptz NOT NULL CHECK (extract(epoch FROM starts_at) % 900 = 0),
    steps integer NOT NULL CHECK (steps BETWEEN 1 AND 5000),
    distance_meters integer CHECK (distance_meters BETWEEN 0 AND 15000),
    calories integer CHECK (calories BETWEEN 0 AND 1000),
    PRIMARY KEY (user_id, starts_at)
);

-- At most one heart rate for each minute.
CREATE TABLE wecan.band_heart_rates (
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    measured_at timestamptz NOT NULL CHECK (extract(epoch FROM measured_at) % 60 = 0),
    beats_per_minute smallint NOT NULL CHECK (beats_per_minute BETWEEN 25 AND 250),
    PRIMARY KEY (user_id, measured_at)
);

-- As before, with the readings.
CREATE OR REPLACE FUNCTION wecan.delete_band_data(account uuid)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    DELETE FROM wecan.band_heart_rates WHERE user_id = account;
    DELETE FROM wecan.band_steps WHERE user_id = account;
    DELETE FROM wecan.band_connections WHERE user_id = account;
    DELETE FROM wecan.band_permissions WHERE user_id = account;
$$;

COMMIT;

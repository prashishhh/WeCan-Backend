-- The age on a person's own profile (decision C53), so that the app can show what others would see before the person
-- turns it on.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- The age in years of an account that may use Discovery, by the UTC date as in visible_people, or null for any other.
-- The role that asks still cannot read the birth date, and nothing is stored.
CREATE FUNCTION wecan.discovery_age(account uuid)
RETURNS integer
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT date_part('year', age((statement_timestamp() AT TIME ZONE 'UTC')::date, p.date_of_birth))::integer
    FROM wecan.user_profiles p
    WHERE p.user_id = account AND wecan.can_use_discovery(account)
$$;
REVOKE ALL ON FUNCTION wecan.discovery_age(uuid) FROM PUBLIC;

COMMIT;

-- People (step D7; Discovery requirements section 5, decisions C13, C30 and C38): what a list of people may read about
-- somebody who chose to appear. It adds two views and two functions, and changes nothing that exists.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- The profiles whose holders chose to appear, with everything a stranger may read. The age is there only when its holder
-- shows it, so a filter by age can never find somebody who hides theirs. The birth date, the full name and every contact
-- stay out. A row here is not yet a permission: wecan.can_discover decides for each viewer.
CREATE VIEW wecan.visible_people WITH (security_barrier = true) AS
SELECT p.user_id, n.display_name, u.username, p.area_code, p.bio, p.updated_at,
       CASE WHEN p.show_age THEN
           date_part('year', age((statement_timestamp() AT TIME ZONE 'UTC')::date, n.date_of_birth))::integer
       END AS age
FROM wecan.discovery_profiles p
JOIN wecan.users u ON u.id = p.user_id
JOIN wecan.user_profiles n ON n.user_id = p.user_id
WHERE p.visible_since IS NOT NULL AND u.status = 1;

-- The photos that others may see. The main one is first, whatever its position.
CREATE VIEW wecan.shown_photos WITH (security_barrier = true) AS
SELECT m.id, m.owner_id, m.storage_key, m.position, m.id = wecan.main_photo(m.owner_id) AS is_main
FROM wecan.media_files m
WHERE m.purpose = 1 AND m.state = 2;

-- How far the centre of every city and municipality is from the centre of one of them, in kilometres on a straight line
-- over the ground. The centres themselves stay unreadable.
CREATE FUNCTION wecan.area_distances(from_area text)
RETURNS TABLE (area_code text, km double precision)
LANGUAGE sql STABLE SECURITY DEFINER ROWS 753
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT a.code, 2 * 6371 * asin(least(1, sqrt(
        power(sind((a.latitude - f.latitude)::double precision / 2), 2)
        + cosd(f.latitude::double precision) * cosd(a.latitude::double precision)
          * power(sind((a.longitude - f.longitude)::double precision / 2), 2))))
    FROM wecan.areas f CROSS JOIN wecan.areas a
    WHERE f.code = from_area AND f.kind >= 3 AND a.kind >= 3
$$;
REVOKE ALL ON FUNCTION wecan.area_distances(text) FROM PUBLIC;

-- Which parts of the setup an account has done (decisions C5 to C7). Features ask it before somebody may take part, and
-- learn nothing of the answers. It gives one row for every account.
CREATE FUNCTION wecan.profile_setup(account uuid)
RETURNS TABLE (has_intents boolean, has_interests boolean, has_area boolean, has_bio boolean, has_photo boolean)
LANGUAGE sql STABLE SECURITY DEFINER ROWS 1
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (SELECT FROM wecan.user_intents WHERE user_id = account),
           EXISTS (SELECT FROM wecan.user_interests WHERE user_id = account),
           EXISTS (SELECT FROM wecan.discovery_profiles WHERE user_id = account AND area_code IS NOT NULL),
           EXISTS (SELECT FROM wecan.discovery_profiles WHERE user_id = account AND bio IS NOT NULL),
           wecan.main_photo(account) IS NOT NULL
$$;
REVOKE ALL ON FUNCTION wecan.profile_setup(uuid) FROM PUBLIC;

COMMIT;

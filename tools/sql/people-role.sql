-- Least-privilege role for browsing people and opening a profile (step D7). Its connection string is
-- ConnectionStrings:WeCanPeople. Shared by the test cluster and the local database. Production grants must match. Review
-- every change here as a security change.
--
-- It only reads. Of somebody else it sees what their holder chose to show, through views that hold no birth date, full
-- name or contact. It learns that two people may not see each other as a yes or no, never as a block, and it knows that
-- two people are in contact without the words they wrote.
CREATE ROLE wecan_people LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_people;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_people;
GRANT EXECUTE ON FUNCTION wecan.can_discover(uuid, uuid) TO wecan_people;
GRANT EXECUTE ON FUNCTION wecan.person_by_username(uuid, text) TO wecan_people;
GRANT EXECUTE ON FUNCTION wecan.main_photo(uuid) TO wecan_people;
GRANT EXECUTE ON FUNCTION wecan.area_distances(text) TO wecan_people;
GRANT EXECUTE ON FUNCTION wecan.profile_setup(uuid) TO wecan_people;

GRANT SELECT ON wecan.visible_people, wecan.shown_photos, wecan.area_choices TO wecan_people;
GRANT SELECT ON wecan.user_intents, wecan.user_interests, wecan.user_languages TO wecan_people;
-- The caller's own area, also while they are hidden.
GRANT SELECT (user_id, area_code) ON wecan.discovery_profiles TO wecan_people;
GRANT SELECT (id, low_id, high_id, requester_id, status, expires_at, closed_at) ON wecan.connections TO wecan_people;
-- Whom the caller already decided about, so that a card does not come back. What they decided stays unreadable.
GRANT SELECT (user_id, other_id, expires_at) ON wecan.people_choices TO wecan_people;

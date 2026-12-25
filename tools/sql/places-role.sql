-- Least-privilege role for Places (step D13). Its connection string is ConnectionStrings:WeCanPlaces. Shared by the test
-- cluster and the local database. Production grants must match. Review every change here as a security change.
--
-- It reads the listed places and nothing about people. It changes places only by handing one complete reading of
-- OpenStreetMap to a function, which keeps the corrections of the team. Staff work on places through the moderation role.
CREATE ROLE wecan_places LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_places;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_places;
GRANT EXECUTE ON FUNCTION wecan.search_query(text) TO wecan_places;
GRANT SELECT ON wecan.listed_places TO wecan_places;
GRANT EXECUTE ON FUNCTION wecan.place_name(uuid) TO wecan_places;
GRANT SELECT ON wecan.place_categories TO wecan_places;
GRANT SELECT ON wecan.area_choices TO wecan_places;

-- The refresh.
GRANT EXECUTE ON FUNCTION wecan.begin_place_refresh(interval, interval, timestamptz) TO wecan_places;
GRANT EXECUTE ON FUNCTION wecan.refresh_places(uuid, text[], jsonb[], timestamptz) TO wecan_places;
GRANT SELECT (id, started_at, outcome), UPDATE (finished_at, outcome) ON wecan.place_refreshes TO wecan_places;

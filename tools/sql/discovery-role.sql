-- Least-privilege role for the parts of Discovery that its features share (step D5): switches and saved items. Its
-- connection string is ConnectionStrings:WeCanDiscovery. Shared by the test cluster and the local database. Production
-- grants must match. Review every change here as a security change.
--
-- It reads which features are open and keeps each person's saved items. It cannot open a feature, and reaches no account,
-- profile or content.
CREATE ROLE wecan_discovery LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_discovery;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_discovery;
GRANT EXECUTE ON FUNCTION wecan.lock_discovery_account(uuid) TO wecan_discovery;
GRANT SELECT (feature, is_on) ON wecan.feature_switches TO wecan_discovery;
GRANT SELECT, INSERT, DELETE ON wecan.saved_items TO wecan_discovery;

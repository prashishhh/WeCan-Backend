-- Least-privilege role for fitness bands. Its connection string is ConnectionStrings:WeCanBand. Shared by the test
-- cluster and the local database. Production grants must match. Review every change here as a security change.
--
-- It keeps the permissions and the band of a person. It cannot read an account, a contact, a name, a birth date or the
-- consent history, and no other role reads what it keeps.
CREATE ROLE wecan_band LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_band;

-- Eligibility is answered without exposing the account's status or birth date.
GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_band;
GRANT EXECUTE ON FUNCTION wecan.lock_discovery_account(uuid) TO wecan_band;
GRANT EXECUTE ON FUNCTION wecan.hold_account(uuid) TO wecan_band;

GRANT SELECT, INSERT, DELETE, UPDATE (consent_document_id, given_at) ON wecan.band_permissions TO wecan_band;
GRANT SELECT, INSERT, DELETE, UPDATE (model, firmware_version, last_saved_at) ON wecan.band_connections TO wecan_band;

-- Readings are added and corrected one by one. They are deleted only all together, through the function.
GRANT SELECT, INSERT, UPDATE (steps, distance_meters, calories) ON wecan.band_steps TO wecan_band;
GRANT SELECT, INSERT, UPDATE (beats_per_minute) ON wecan.band_heart_rates TO wecan_band;
GRANT EXECUTE ON FUNCTION wecan.delete_band_data(uuid) TO wecan_band;

-- Every decision is added to the consent history. The role cannot read, change or delete it.
GRANT SELECT (id, document_type, version, document_url, published_at) ON wecan.consent_documents TO wecan_band;
GRANT INSERT (id, user_id, consent_document_id, action, recorded_at) ON wecan.user_consents TO wecan_band;

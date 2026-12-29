-- Least-privilege role for a person's own Discovery profile (step D1). Its connection string is
-- ConnectionStrings:WeCanDiscoveryProfile. Shared by the test cluster and the local database. Production grants must
-- match. Review every change here as a security change.
--
-- It reads and saves the profile's answers, turns its visibility on and off with the matching consent record, and reads
-- the lists people choose from. It cannot read any account, contact, name, birth date or consent history, read the
-- centre of an area, change a list, or delete a profile.
CREATE ROLE wecan_discovery_profile LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_discovery_profile;

-- Eligibility is answered without exposing the account's status or birth date.
GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_discovery_profile;
GRANT EXECUTE ON FUNCTION wecan.lock_discovery_account(uuid) TO wecan_discovery_profile;

-- The age in years for the person's own profile, without the birth date (decision C53).
GRANT EXECUTE ON FUNCTION wecan.discovery_age(uuid) TO wecan_discovery_profile;

-- Whether the person has an approved photo that can come first (step D6).
GRANT EXECUTE ON FUNCTION wecan.main_photo(uuid) TO wecan_discovery_profile;

GRANT SELECT (user_id, area_code, bio, show_age, visible_since, consent_document_id, updated_at),
      INSERT (user_id, area_code, bio, show_age, created_at, updated_at),
      UPDATE (area_code, bio, show_age, visible_since, consent_document_id, updated_at)
    ON wecan.discovery_profiles TO wecan_discovery_profile;

-- Saving replaces the chosen values of each list.
GRANT SELECT, INSERT, DELETE ON wecan.user_intents TO wecan_discovery_profile;
GRANT SELECT, INSERT, DELETE ON wecan.user_interests TO wecan_discovery_profile;
GRANT SELECT, INSERT, DELETE ON wecan.user_languages TO wecan_discovery_profile;

-- The lists. Areas are read through a view without their centres.
GRANT SELECT ON wecan.interests TO wecan_discovery_profile;
GRANT SELECT ON wecan.languages TO wecan_discovery_profile;
GRANT SELECT ON wecan.activity_categories TO wecan_discovery_profile;
GRANT SELECT ON wecan.area_choices TO wecan_discovery_profile;
GRANT EXECUTE ON FUNCTION wecan.fold_area_name(text) TO wecan_discovery_profile;

-- Appearing records an acceptance of the current discovery document, hiding records its withdrawal. The role cannot
-- read, change or delete the consent history.
GRANT SELECT (id, document_type, version, document_url, published_at) ON wecan.consent_documents
    TO wecan_discovery_profile;
GRANT INSERT (id, user_id, consent_document_id, action, recorded_at) ON wecan.user_consents
    TO wecan_discovery_profile;

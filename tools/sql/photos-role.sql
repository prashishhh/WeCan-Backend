-- Least-privilege role for a person's own photos (step D6) and for covers (step D12). Its connection string is ConnectionStrings:WeCanPhotos.
-- Shared by the test cluster and the local database. Production grants must match. Review every change here as a security
-- change.
--
-- It adds, orders and removes photos and clears away files that nothing shows any more. It cannot approve or refuse a
-- photo, and reaches no account, profile or report. Whether somebody may change a cover it asks a function, and reads no
-- event or community.
CREATE ROLE wecan_photos LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_photos;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_photos;
GRANT EXECUTE ON FUNCTION wecan.lock_discovery_account(uuid) TO wecan_photos;
GRANT EXECUTE ON FUNCTION wecan.lock_photos(uuid) TO wecan_photos;
GRANT EXECUTE ON FUNCTION wecan.main_photo(uuid) TO wecan_photos;
GRANT EXECUTE ON FUNCTION wecan.remove_photo(uuid, timestamptz) TO wecan_photos;
GRANT EXECUTE ON FUNCTION wecan.is_reported_photo(uuid, uuid) TO wecan_photos;
GRANT EXECUTE ON FUNCTION wecan.lock_cover_subject(uuid, smallint, uuid, timestamptz) TO wecan_photos;

GRANT SELECT, INSERT (id, owner_id, purpose, subject_id, storage_key, state, position, replaces_id, uploaded_at),
      UPDATE (position), DELETE
    ON wecan.media_files TO wecan_photos;
GRANT SELECT, INSERT, UPDATE (due_at), DELETE ON wecan.media_removals TO wecan_photos;

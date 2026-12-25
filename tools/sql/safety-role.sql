-- Least-privilege role for blocks, reports and the banned word list (step D2). Its connection string is
-- ConnectionStrings:WeCanSafety. Shared by the test cluster and the local database. Production grants must match. Review
-- every change here as a security change.
--
-- It changes blocks, adds reports and reads the banned words. It can add a report but never read its note or copied
-- text, close it or delete it: only staff read reports, through their own role. Of an account it reads only the names
-- that a block list shows. It cannot read a contact, a birth date or a profile, except the copy one report keeps.
CREATE ROLE wecan_safety LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_safety;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_safety;
GRANT EXECUTE ON FUNCTION wecan.lock_discovery_account(uuid) TO wecan_safety;
GRANT EXECUTE ON FUNCTION wecan.lock_pair(uuid, uuid) TO wecan_safety;

GRANT SELECT, INSERT, DELETE ON wecan.blocks TO wecan_safety;
GRANT SELECT (id, status, username) ON wecan.users TO wecan_safety;
GRANT SELECT (user_id, display_name) ON wecan.user_profiles TO wecan_safety;

GRANT SELECT (id, reporter_id, target_type, target_id, reason, status, created_at),
      INSERT (id, reporter_id, target_type, target_id, subject_id, reason, note, content_copy, created_at)
    ON wecan.reports TO wecan_safety;
GRANT EXECUTE ON FUNCTION wecan.report_target(uuid, smallint, uuid) TO wecan_safety;

GRANT SELECT (word, is_active) ON wecan.banned_words TO wecan_safety;

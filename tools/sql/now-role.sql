-- Least-privilege role for WE CAN NOW (step D8). Its connection string is ConnectionStrings:WeCanNow. Shared by the test
-- cluster and the local database. Production grants must match. Review every change here as a security change.
--
-- It keeps the sessions and their invitations, and leaves an event for each one that someone should hear about. Of other
-- people it reads the names and the main photo a card shows. It learns that two people may not deal with each other as a
-- yes or no, never as a block, and it cannot read a message, a contact, a birth date or the centre of an area.
CREATE ROLE wecan_now LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_now;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_now;
GRANT EXECUTE ON FUNCTION wecan.lock_discovery_account(uuid) TO wecan_now;
GRANT EXECUTE ON FUNCTION wecan.lock_visibility(uuid) TO wecan_now;
GRANT EXECUTE ON FUNCTION wecan.hold_account(uuid) TO wecan_now;
GRANT EXECUTE ON FUNCTION wecan.lock_pair(uuid, uuid) TO wecan_now;
GRANT EXECUTE ON FUNCTION wecan.may_interact(uuid, uuid) TO wecan_now;
GRANT EXECUTE ON FUNCTION wecan.can_discover(uuid, uuid) TO wecan_now;
GRANT EXECUTE ON FUNCTION wecan.profile_setup(uuid) TO wecan_now;

-- A session is closed or made longer only through a function, which also takes care of what belongs to it.
GRANT SELECT, DELETE,
      INSERT (id, user_id, intents, category_code, note, area_code, audience, starts_at, ends_at),
      UPDATE (status, ending_told_at)
    ON wecan.now_sessions TO wecan_now;
GRANT SELECT,
      INSERT (id, session_id, inviter_id, note, created_at),
      UPDATE (status, accepted_at, closed_at)
    ON wecan.now_invitations TO wecan_now;
GRANT EXECUTE ON FUNCTION wecan.close_now_session(uuid, smallint, timestamptz) TO wecan_now;
GRANT EXECUTE ON FUNCTION wecan.extend_now_session(uuid, timestamptz, timestamptz) TO wecan_now;
GRANT INSERT (kind, recipient_id, actor_id, subject_id, is_withdrawal, created_at)
    ON wecan.outbox_events TO wecan_now;

-- Who may see a session: people in the same area with a shared intent, or connections.
GRANT SELECT (user_id, area_code) ON wecan.discovery_profiles TO wecan_now;
GRANT SELECT (user_id, intent) ON wecan.user_intents TO wecan_now;
-- A card also says whether the two are connected or one of them asked, and never with which words.
GRANT SELECT (id, low_id, high_id, requester_id, status, expires_at) ON wecan.connections TO wecan_now;

-- What a card shows.
GRANT SELECT (id, username) ON wecan.users TO wecan_now;
GRANT SELECT (user_id, display_name) ON wecan.user_profiles TO wecan_now;
GRANT SELECT ON wecan.shown_photos TO wecan_now;
GRANT EXECUTE ON FUNCTION wecan.main_photo(uuid) TO wecan_now;
GRANT SELECT ON wecan.area_choices TO wecan_now;
GRANT SELECT ON wecan.activity_categories TO wecan_now;

-- An accepted invitation opens the chat of the two people. The role reads which chat it is, and never a message.
GRANT EXECUTE ON FUNCTION wecan.open_private_chat(uuid, uuid, smallint, uuid, timestamptz, timestamptz) TO wecan_now;
GRANT SELECT (kind, source_id, conversation_id) ON wecan.conversation_links TO wecan_now;

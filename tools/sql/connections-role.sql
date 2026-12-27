-- Least-privilege role for connection requests and connections (step D3). Its connection string is
-- ConnectionStrings:WeCanConnections. Shared by the test cluster and the local database. Production grants must match.
-- Review every change here as a security change.
--
-- It keeps the requests and connections between two people, and leaves an event for each one that someone should hear
-- about. Of an account it reads only the names a list shows, and of a profile only whether it is visible. It learns that
-- two people may not deal with each other as a yes or no, never as a block.
CREATE ROLE wecan_connections LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_connections;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_connections;
GRANT EXECUTE ON FUNCTION wecan.lock_discovery_account(uuid) TO wecan_connections;
GRANT EXECUTE ON FUNCTION wecan.lock_pair(uuid, uuid) TO wecan_connections;
GRANT EXECUTE ON FUNCTION wecan.may_interact(uuid, uuid) TO wecan_connections;
GRANT EXECUTE ON FUNCTION wecan.can_discover(uuid, uuid) TO wecan_connections;

GRANT SELECT, DELETE,
      INSERT (id, low_id, high_id, requester_id, introduction, created_at, expires_at, status, accepted_at, is_match),
      UPDATE (status, introduction, accepted_at, closed_at)
    ON wecan.connections TO wecan_connections;
GRANT INSERT (kind, recipient_id, actor_id, subject_id, is_withdrawal, created_at)
    ON wecan.outbox_events TO wecan_connections;
GRANT SELECT (id, username) ON wecan.users TO wecan_connections;
GRANT SELECT (user_id, display_name) ON wecan.user_profiles TO wecan_connections;
GRANT SELECT (user_id, visible_since) ON wecan.discovery_profiles TO wecan_connections;

-- An accepted request opens the chat of the two people, and a removed connection ends that reason for it (step D4). The
-- role reads which chat belongs to a connection, and never a message.
GRANT EXECUTE ON FUNCTION wecan.open_private_chat(uuid, uuid, smallint, uuid, timestamptz, timestamptz)
    TO wecan_connections;
GRANT EXECUTE ON FUNCTION wecan.end_chat_link(smallint, uuid, timestamptz) TO wecan_connections;
GRANT SELECT (kind, source_id, conversation_id) ON wecan.conversation_links TO wecan_connections;

-- The main photo beside a person's name (step D7).
GRANT EXECUTE ON FUNCTION wecan.main_photo(uuid) TO wecan_connections;
GRANT SELECT ON wecan.shown_photos TO wecan_connections;

-- The private choices of swiping, which become a connection when both people want one (decision C49).
GRANT SELECT, DELETE,
      INSERT (user_id, other_id, wants_contact, created_at, expires_at),
      UPDATE (wants_contact, created_at, expires_at)
    ON wecan.people_choices TO wecan_connections;

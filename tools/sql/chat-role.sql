-- Least-privilege role for text chat and the signals of the live connection (step D4). Its connection string is
-- ConnectionStrings:WeCanChat. Shared by the test cluster and the local database. Production grants must match. Review
-- every change here as a security change.
--
-- It adds and reads messages for the members of a chat. It cannot change a message, open a chat, add a member
-- or give a chat another reason to stay open: only the feature in which both people agreed does that.
CREATE ROLE wecan_chat LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_chat;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_chat;
GRANT EXECUTE ON FUNCTION wecan.lock_discovery_account(uuid) TO wecan_chat;
GRANT EXECUTE ON FUNCTION wecan.chat_state(uuid, timestamptz) TO wecan_chat;
GRANT EXECUTE ON FUNCTION wecan.signal_live(text, uuid, uuid[]) TO wecan_chat;

GRANT SELECT, UPDATE (last_sequence, last_activity_at) ON wecan.conversations TO wecan_chat;
GRANT SELECT, UPDATE (left_at, last_read_sequence, is_muted) ON wecan.conversation_members TO wecan_chat;
GRANT SELECT (kind, conversation_id, started_at) ON wecan.conversation_links TO wecan_chat;
GRANT SELECT, INSERT ON wecan.messages TO wecan_chat;
GRANT INSERT (kind, recipient_id, actor_id, subject_id, is_withdrawal, created_at)
    ON wecan.outbox_events TO wecan_chat;
GRANT SELECT (id, username) ON wecan.users TO wecan_chat;
GRANT SELECT (user_id, display_name) ON wecan.user_profiles TO wecan_chat;

-- The main photo beside a person's name (step D7).
GRANT EXECUTE ON FUNCTION wecan.main_photo(uuid) TO wecan_chat;
GRANT SELECT ON wecan.shown_photos TO wecan_chat;

-- The group chat of an activity shows its title. Two people with a block between them do not read each other there, and
-- the role learns only that they do not (step D9).
GRANT SELECT (id, title, removed_at) ON wecan.activities TO wecan_chat;
GRANT EXECUTE ON FUNCTION wecan.stops_seeing(uuid, uuid) TO wecan_chat;
-- The names somebody had when they blocked the reader. It answers nothing else about blocks.
GRANT EXECUTE ON FUNCTION wecan.names_before_block(uuid, uuid) TO wecan_chat;

-- Deleting an own message and typing (decision C55). The function empties a message only for its sender.
GRANT EXECUTE ON FUNCTION wecan.delete_own_message(uuid, uuid, uuid, timestamptz) TO wecan_chat;
GRANT EXECUTE ON FUNCTION wecan.signal_typing(uuid, uuid, text, uuid[]) TO wecan_chat;

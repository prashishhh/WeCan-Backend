-- Least-privilege role for Communities (step D11). Its connection string is ConnectionStrings:WeCanCommunities. Shared by
-- the test cluster and the local database. Production grants must match. Review every change here as a security change.
--
-- It keeps communities, their members and what they write, and leaves an event for each thing that someone should hear
-- about. It cannot change the state of a community: staff open one, and a function closes one. Of other people it reads
-- the name and the main photo of those who appear. It learns that two people may not deal with each other as a yes or
-- no, never as a block.
CREATE ROLE wecan_communities LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_communities;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.search_query(text) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.lock_discovery_account(uuid) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.hold_account(uuid) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.lock_pair(uuid, uuid) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.may_interact(uuid, uuid) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.can_discover(uuid, uuid) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.profile_setup(uuid) TO wecan_communities;

GRANT SELECT, DELETE,
      INSERT (id, name, description, rules, category_code, scope, area_code, visibility, joining, founder_id,
              created_at, updated_at),
      UPDATE (name, description, rules, category_code, scope, area_code, visibility, joining, updated_at)
    ON wecan.communities TO wecan_communities;
GRANT SELECT, DELETE,
      INSERT (community_id, user_id, role, state, created_at, joined_at, role_at, invited_at, invited_by),
      UPDATE (role, state, created_at, joined_at, role_at, invited_at, invited_by, needs_approval, closed_at,
              posts_read_at)
    ON wecan.community_members TO wecan_communities;
-- A deleted text leaves its place, so a post or reply is emptied and not removed.
GRANT SELECT, DELETE, INSERT (id, community_id, author_id, client_id, text, created_at), UPDATE (text, deleted_at)
    ON wecan.community_posts TO wecan_communities;
GRANT SELECT, INSERT (id, post_id, author_id, client_id, text, created_at), UPDATE (text, deleted_at)
    ON wecan.community_replies TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.sees_community(uuid, uuid) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.reads_community(uuid, uuid) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.stops_seeing(uuid, uuid) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.send_check(smallint, uuid, uuid, jsonb, timestamptz) TO wecan_communities;
-- Changes of public content that wait for staff.
GRANT EXECUTE ON FUNCTION wecan.propose_change(smallint, uuid, uuid, jsonb, jsonb, jsonb, timestamptz) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.withdraw_change(smallint, uuid) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.waiting_change(smallint, uuid) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.close_community(uuid, timestamptz) TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.settle_community_requests(uuid, timestamptz) TO wecan_communities;
GRANT INSERT (kind, recipient_id, actor_id, subject_id, is_withdrawal, created_at)
    ON wecan.outbox_events TO wecan_communities;

-- An owner or admin invites their connections.
GRANT SELECT (low_id, high_id, status) ON wecan.connections TO wecan_communities;

-- What a card and the list of members show.
GRANT SELECT (id, username) ON wecan.users TO wecan_communities;
GRANT SELECT (user_id, display_name) ON wecan.user_profiles TO wecan_communities;
GRANT SELECT ON wecan.shown_photos TO wecan_communities;
GRANT SELECT ON wecan.covers TO wecan_communities;
GRANT EXECUTE ON FUNCTION wecan.main_photo(uuid) TO wecan_communities;
GRANT SELECT ON wecan.area_choices TO wecan_communities;
GRANT SELECT ON wecan.activity_categories TO wecan_communities;

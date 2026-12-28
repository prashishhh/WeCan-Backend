-- Least-privilege role for Activities (step D9). Its connection string is ConnectionStrings:WeCanActivities. Shared by the
-- test cluster and the local database. Production grants must match. Review every change here as a security change.
--
-- It keeps activities and their members, and leaves an event for each thing that someone should hear about. Of other
-- people it reads the name and the main photo of those who appear. It learns that two people may not deal with each other
-- as a yes or no, never as a block. It opens and closes group chats through functions and cannot read a message.
CREATE ROLE wecan_activities LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_activities;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.search_query(text) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.lock_discovery_account(uuid) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.hold_account(uuid) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.lock_pair(uuid, uuid) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.may_interact(uuid, uuid) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.can_discover(uuid, uuid) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.profile_setup(uuid) TO wecan_activities;

-- An activity is completed or cancelled only through the function, which also closes what belongs to it.
GRANT SELECT, DELETE,
      INSERT (id, host_id, title, description, category_code, area_code, starts_at, ends_at, time_zone, meeting_place,
              place_id, place_for_everyone, capacity, joining, visibility, community_id, cost_note, created_at, updated_at,
              client_id),
      UPDATE (state, title, description, category_code, area_code, starts_at, ends_at, time_zone, meeting_place,
              place_id, place_for_everyone, capacity, joining, visibility, community_id, cost_note, updated_at, published_at,
              reminder_at)
    ON wecan.activities TO wecan_activities;
GRANT SELECT, DELETE,
      INSERT (activity_id, user_id, state, asked_count, created_at, invited_at, joined_at),
      UPDATE (state, asked_count, invited_at, joined_at, closed_at)
    ON wecan.activity_members TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.close_activity(uuid, smallint, timestamptz) TO wecan_activities;
GRANT INSERT (kind, recipient_id, actor_id, subject_id, is_withdrawal, created_at, changes)
    ON wecan.outbox_events TO wecan_activities;

-- A host invites their connections.
GRANT SELECT (low_id, high_id, status) ON wecan.connections TO wecan_activities;

-- An activity can belong to a community. The role learns the name of one that a viewer may see, and nothing else of it.
GRANT EXECUTE ON FUNCTION wecan.may_link_community(uuid, uuid) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.plan_place(uuid) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.shown_place(uuid) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.community_link(uuid, uuid, uuid) TO wecan_activities;

-- What a card shows.
GRANT SELECT (id, username) ON wecan.users TO wecan_activities;
GRANT SELECT (user_id, display_name) ON wecan.user_profiles TO wecan_activities;
GRANT SELECT ON wecan.shown_photos TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.main_photo(uuid) TO wecan_activities;
GRANT SELECT ON wecan.area_choices TO wecan_activities;
GRANT SELECT ON wecan.activity_categories TO wecan_activities;

-- The group chat. The role finds which chat belongs to an activity, and never a message.
GRANT EXECUTE ON FUNCTION wecan.open_group_chat(uuid, uuid, timestamptz, timestamptz) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.join_group_chat(uuid, uuid, timestamptz) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.leave_group_chat(uuid, uuid, timestamptz) TO wecan_activities;
GRANT EXECUTE ON FUNCTION wecan.close_group_chat(uuid, timestamptz) TO wecan_activities;
GRANT SELECT (id, activity_id) ON wecan.conversations TO wecan_activities;

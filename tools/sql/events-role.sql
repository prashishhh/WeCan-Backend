-- Least-privilege role for Events (step D12). Its connection string is ConnectionStrings:WeCanEvents. Shared by the test
-- cluster and the local database. Production grants must match. Review every change here as a security change.
--
-- It keeps events, registrations and updates, and leaves an event for each thing that someone should hear about. It cannot
-- change the state of an event: functions publish, close and send one to staff, so nothing goes around their check. Of
-- other people it reads the name and the main photo of those who appear. It learns that two people may not deal with each
-- other as a yes or no, never as a block.
CREATE ROLE wecan_events LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_events;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.search_query(text) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.lock_discovery_account(uuid) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.hold_account(uuid) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.lock_pair(uuid, uuid) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.may_interact(uuid, uuid) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.can_discover(uuid, uuid) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.profile_setup(uuid) TO wecan_events;

GRANT SELECT, DELETE,
      INSERT (id, organizer_id, title, description, category_code, area_code, starts_at, ends_at, time_zone, venue,
              place_id, online_link, capacity, registration_ends_at, visibility, community_id, created_at, updated_at,
              client_id),
      UPDATE (title, description, category_code, area_code, starts_at, ends_at, time_zone, venue, place_id, online_link,
              capacity, registration_ends_at, visibility, community_id, updated_at, reminder_at)
    ON wecan.events TO wecan_events;
GRANT SELECT, DELETE, INSERT (event_id, user_id, state, registered_at), UPDATE (state, registered_at, closed_at)
    ON wecan.event_registrations TO wecan_events;
GRANT SELECT, INSERT ON wecan.event_updates TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.publish_event(uuid, timestamptz) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.checks_events_of(uuid) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.send_check(smallint, uuid, uuid, jsonb, timestamptz) TO wecan_events;
-- Changes of public content that wait for staff.
GRANT EXECUTE ON FUNCTION wecan.propose_change(smallint, uuid, uuid, jsonb, jsonb, jsonb, timestamptz) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.withdraw_change(smallint, uuid) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.waiting_change(smallint, uuid) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.expire_event_change(uuid, timestamptz) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.expire_event_check(uuid, timestamptz) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.close_event(uuid, smallint, timestamptz) TO wecan_events;
GRANT INSERT (kind, recipient_id, actor_id, subject_id, is_withdrawal, created_at, changes)
    ON wecan.outbox_events TO wecan_events;

-- An event can belong to a community. The role learns the name of one that a viewer may see, and nothing else of it.
GRANT EXECUTE ON FUNCTION wecan.may_link_community(uuid, uuid) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.plan_place(uuid) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.shown_place(uuid) TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.community_link(uuid, uuid, uuid) TO wecan_events;

-- What a card shows.
GRANT SELECT (id, username) ON wecan.users TO wecan_events;
GRANT SELECT (user_id, display_name) ON wecan.user_profiles TO wecan_events;
GRANT SELECT ON wecan.shown_photos TO wecan_events;
GRANT SELECT ON wecan.covers TO wecan_events;
GRANT EXECUTE ON FUNCTION wecan.main_photo(uuid) TO wecan_events;
GRANT SELECT ON wecan.area_choices TO wecan_events;
GRANT SELECT ON wecan.activity_categories TO wecan_events;

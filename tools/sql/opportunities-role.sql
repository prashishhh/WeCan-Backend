-- Least-privilege role for Opportunities (step D14). Its connection string is ConnectionStrings:WeCanOpportunities. Shared
-- by the test cluster and the local database. Production grants must match. Review every change here as a security change.
--
-- It keeps listings, the skills they look for and the applications to them. It cannot change the state of a listing: functions close it and send it
-- to staff, so nothing goes around their check. Of other people it reads the name and the main photo of those who
-- publish or apply. It learns that two people may not deal with each other as a yes or no, never as a block.
CREATE ROLE wecan_opportunities LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_opportunities;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.search_query(text) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.lock_discovery_account(uuid) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.hold_account(uuid) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.lock_visibility(uuid) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.lock_pair(uuid, uuid) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.may_interact(uuid, uuid) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.can_discover(uuid, uuid) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.profile_setup(uuid) TO wecan_opportunities;

GRANT SELECT, DELETE,
      INSERT (id, publisher_id, title, description, category_code, arrangement, area_code, community_id, deadline_at,
              created_at, updated_at, client_id),
      UPDATE (title, description, category_code, arrangement, area_code, community_id, deadline_at, updated_at,
              reminder_at)
    ON wecan.opportunities TO wecan_opportunities;
GRANT SELECT, INSERT, DELETE ON wecan.opportunity_skills TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.send_check(smallint, uuid, uuid, jsonb, timestamptz) TO wecan_opportunities;
-- Changes of public content that wait for staff.
GRANT EXECUTE ON FUNCTION wecan.propose_change(smallint, uuid, uuid, jsonb, jsonb, jsonb, timestamptz) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.withdraw_change(smallint, uuid) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.waiting_change(smallint, uuid) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.expire_opportunity_check(uuid, timestamptz) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.close_opportunity(uuid, smallint, timestamptz) TO wecan_opportunities;
GRANT INSERT (kind, recipient_id, actor_id, subject_id, is_withdrawal, created_at)
    ON wecan.outbox_events TO wecan_opportunities;

-- Applications. An accepted one opens the chat of the two people. The role reads which chat it is, and never a message.
GRANT SELECT, DELETE,
      INSERT (id, opportunity_id, applicant_id, title, introduction, applied_at),
      UPDATE (state, title, introduction, asked_count, applied_at, closed_at)
    ON wecan.opportunity_applications TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.withdraw_applications(uuid, uuid, timestamptz) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.open_private_chat(uuid, uuid, smallint, uuid, timestamptz, timestamptz)
    TO wecan_opportunities;
GRANT SELECT (kind, source_id, conversation_id) ON wecan.conversation_links TO wecan_opportunities;

-- A listing can belong to a community. The role learns the name of one that a viewer may see, and nothing else of it.
GRANT EXECUTE ON FUNCTION wecan.may_link_community(uuid, uuid) TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.community_link(uuid, uuid, uuid) TO wecan_opportunities;

-- What a card shows.
GRANT SELECT (id, username) ON wecan.users TO wecan_opportunities;
GRANT SELECT (user_id, display_name) ON wecan.user_profiles TO wecan_opportunities;
GRANT SELECT ON wecan.shown_photos TO wecan_opportunities;
GRANT EXECUTE ON FUNCTION wecan.main_photo(uuid) TO wecan_opportunities;
GRANT SELECT ON wecan.area_choices TO wecan_opportunities;
GRANT SELECT ON wecan.opportunity_categories, wecan.skills TO wecan_opportunities;

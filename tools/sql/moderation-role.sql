-- Least-privilege role for the work of staff: the waiting list, reports, actions on accounts and the banned words (step
-- D10, part 2). Its connection string is ConnectionStrings:WeCanModeration. Shared by the test cluster and the local
-- database. Production grants must match. Review every change here as a security change.
--
-- It reads the reported copies, never a chat or any other private record. It can find an account by its address, phone
-- number or username, change its status and sign it out, but not change its contacts, names or password, or read a
-- password hash or birth date. It adds to the record of staff actions and reads it, but cannot change it.
CREATE ROLE wecan_moderation LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_moderation;

GRANT EXECUTE ON FUNCTION wecan.staff_may_handle(uuid, uuid) TO wecan_moderation;
GRANT EXECUTE ON FUNCTION wecan.remove_reported_content(smallint, uuid, timestamptz) TO wecan_moderation;

-- Reports and their cases. The note and the copy are emptied 12 months after the case is closed.
GRANT SELECT ON wecan.staff_queue TO wecan_moderation;
GRANT SELECT, UPDATE (closed_at, outcome, first_opened_at) ON wecan.report_cases TO wecan_moderation;
GRANT SELECT, UPDATE (status, closed_at, note, content_copy) ON wecan.reports TO wecan_moderation;

-- Who acts, and the record of it.
GRANT SELECT (id, name, role, status, app_user_id) ON wecan.staff_accounts TO wecan_moderation;
GRANT SELECT, INSERT ON wecan.staff_actions TO wecan_moderation;

-- The feature switches, for managers (corrections, step 7).
GRANT SELECT, UPDATE (is_on, changed_at) ON wecan.feature_switches TO wecan_moderation;

-- The person a decision is about. The email address is read to tell them.
GRANT SELECT (id, status, username, normalized_username, email, normalized_email, email_confirmed, phone_number,
              phone_number_confirmed),
      UPDATE (status)
    ON wecan.users TO wecan_moderation;
GRANT SELECT (user_id, display_name) ON wecan.user_profiles TO wecan_moderation;
GRANT SELECT (user_id, bio, visible_since), UPDATE (visible_since, consent_document_id)
    ON wecan.discovery_profiles TO wecan_moderation;
GRANT SELECT, INSERT, UPDATE (ended_at) ON wecan.account_restrictions TO wecan_moderation;
GRANT INSERT ON wecan.account_notices TO wecan_moderation;
GRANT EXECUTE ON FUNCTION wecan.require_new_name(uuid, smallint, timestamptz) TO wecan_moderation;
GRANT INSERT (kind, recipient_id, actor_id, subject_id, is_withdrawal, created_at)
    ON wecan.outbox_events TO wecan_moderation;

-- A suspension or ban signs out every device and ends an open password reset.
GRANT SELECT (id, user_id, authorization_id, revoked_at), UPDATE (revoked_at) ON wecan.user_sessions TO wecan_moderation;
GRANT SELECT (user_id, revoked_at, issued_at), UPDATE (revoked_at) ON wecan.password_reset_tokens TO wecan_moderation;
GRANT INSERT (id, user_id, event_type, created_at) ON wecan.user_security_events TO wecan_moderation;

GRANT SELECT, INSERT, UPDATE (is_active) ON wecan.banned_words TO wecan_moderation;

-- The check of photos (step D6). Removing one goes through a function, and nothing here deletes a file.
GRANT SELECT, UPDATE (state, position, shows_face, refusal, replaces_id, decided_at, decided_by)
    ON wecan.media_files TO wecan_moderation;
GRANT EXECUTE ON FUNCTION wecan.lock_photos(uuid) TO wecan_moderation;
GRANT EXECUTE ON FUNCTION wecan.main_photo(uuid) TO wecan_moderation;
GRANT EXECUTE ON FUNCTION wecan.remove_photo(uuid, timestamptz) TO wecan_moderation;
GRANT EXECUTE ON FUNCTION wecan.cover_subject(uuid) TO wecan_moderation;

-- The check of content before others see it, and communities without an owner (step D11). The role reads a copy. Opening,
-- refusing and naming an owner go through functions.
GRANT SELECT, DELETE ON wecan.content_checks TO wecan_moderation;
GRANT EXECUTE ON FUNCTION wecan.decide_check(uuid, boolean, text, uuid, timestamptz) TO wecan_moderation;
GRANT SELECT (id, state, name, description, rules, former_owner_id, read_only_at)
    ON wecan.communities TO wecan_moderation;
GRANT SELECT (community_id, user_id, role, state, joined_at) ON wecan.community_members TO wecan_moderation;
GRANT EXECUTE ON FUNCTION wecan.name_community_owner(uuid, uuid, timestamptz) TO wecan_moderation;

-- Places (step D13). Staff add places, correct what the source says and decide what is listed. What the source itself says
-- cannot be changed here.
GRANT SELECT,
      INSERT (id, source, state, name, category_code, address, area_code, latitude, longitude, opening_hours, facilities,
              created_at, updated_at, checked_at),
      UPDATE (state, name, category_code, address, area_code, latitude, longitude, opening_hours, facilities, updated_at,
              checked_at)
    ON wecan.places TO wecan_moderation;
GRANT SELECT ON wecan.place_source_entries TO wecan_moderation;
GRANT SELECT, INSERT, UPDATE, DELETE ON wecan.place_corrections TO wecan_moderation;
-- A cover is added or taken away as a whole. Triggers care for its files, so nothing here deletes one.
GRANT SELECT, INSERT, DELETE ON wecan.place_covers TO wecan_moderation;
GRANT SELECT ON wecan.place_categories TO wecan_moderation;
GRANT SELECT ON wecan.area_choices TO wecan_moderation;
GRANT EXECUTE ON FUNCTION wecan.area_at(numeric, numeric) TO wecan_moderation;
GRANT EXECUTE ON FUNCTION wecan.show_places(uuid[], timestamptz) TO wecan_moderation;

-- Appeals (corrections, step 5). The text is emptied 12 months after the decision.
GRANT SELECT, UPDATE (decided_at, accepted, text) ON wecan.appeals TO wecan_moderation;

-- Coming back after a ban, and old records (corrections, step 6). The role sees which kind of contact matched and never a
-- code. It removes what expired.
GRANT SELECT, DELETE ON wecan.ban_records TO wecan_moderation;
GRANT SELECT (restriction_id, kind), DELETE ON wecan.ban_identifiers TO wecan_moderation;
GRANT SELECT, UPDATE (decided_at, answer, explanation) ON wecan.sign_up_reviews TO wecan_moderation;
GRANT EXECUTE ON FUNCTION wecan.forget_old_records(timestamptz) TO wecan_moderation;

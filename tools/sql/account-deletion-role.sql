-- Least-privilege role for deleting an account at its holder's request (step 5A), and for every other change of an
-- account's state by its holder or by Apple's notifications: deactivating and reactivating (step 5B). Its connection string is
-- ConnectionStrings:WeCanAccountDeletion. Shared by the test cluster and the local database. Production grants must
-- match. Review every change here as a security change.
--
-- It schedules a deletion from a recently signed-in session and signs out the account's devices, offers and accepts
-- the choice to cancel, and, when the 30 days have passed, removes the account's personal data, releases its contacts
-- and holds its username. It cannot read password hashes, profiles or consent history, create accounts or sessions,
-- or read security events.
CREATE ROLE wecan_account_deletion LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_account_deletion;

-- The account's state and the values its notices and username hold need. Completion clears every contact,
-- credential, name and external identifier; the row keeps only its identifier, status and dates.
GRANT SELECT (id, status, email, email_confirmed, username, security_stamp, deletion_requested_at, deletion_due_at,
              deleted_at)
    ON wecan.users TO wecan_account_deletion;
GRANT UPDATE (status, deletion_requested_at, deletion_due_at, deleted_at, username, normalized_username, email,
              normalized_email, email_confirmed, phone_number, phone_number_confirmed, password_hash, security_stamp,
              concurrency_stamp, display_name, issuer, subject, lockout_end, access_failed_count, two_factor_enabled)
    ON wecan.users TO wecan_account_deletion;

-- A request needs a session that signed in or was confirmed within the last few minutes, and signs out every device.
GRANT SELECT (id, user_id, authorization_id, created_at, last_seen_at, expires_at, revoked_at, confirmed_at),
      UPDATE (revoked_at)
    ON wecan.user_sessions TO wecan_account_deletion;

-- The choice to cancel a pending deletion: created after a correct sign-in, used once, removed at completion.
GRANT SELECT (id, user_id, token_hash, credential_stamp, expires_at, used_at),
      INSERT (id, user_id, token_hash, credential_stamp, created_at, expires_at),
      UPDATE (used_at),
      DELETE
    ON wecan.deletion_cancellations TO wecan_account_deletion;

-- Open reset tokens end with the request. At completion every row that belongs to the account and holds personal or
-- sign-in data is removed. Consent history and security events stay, attached to an identifier with no person.
GRANT SELECT (id, user_id, revoked_at, issued_at), UPDATE (revoked_at), DELETE
    ON wecan.password_reset_tokens TO wecan_account_deletion;
GRANT SELECT (id, user_id), DELETE ON wecan.session_selections TO wecan_account_deletion;
GRANT SELECT (id, user_id), DELETE ON wecan.verification_challenges TO wecan_account_deletion;
GRANT SELECT (user_id), DELETE ON wecan.user_profiles TO wecan_account_deletion;
GRANT SELECT (user_id), DELETE ON wecan.user_claims TO wecan_account_deletion;
GRANT SELECT (user_id), DELETE ON wecan.user_tokens TO wecan_account_deletion;
GRANT SELECT (login_provider, provider_key, user_id), DELETE ON wecan.user_logins TO wecan_account_deletion;

-- A Discovery profile is hidden when its account stops being active, and removed at completion with its chosen values,
-- which the foreign keys delete (step D1). The role cannot read any answer. Its code only ever clears the two visibility columns.
GRANT SELECT (user_id, visible_since), UPDATE (visible_since, consent_document_id), DELETE
    ON wecan.discovery_profiles TO wecan_account_deletion;

-- Apple's server-to-server notifications (step 5A): when an Apple ID is deleted, the Apple link is removed only if the
-- account keeps another way to sign in. The function answers whether a password is set without exposing the hash.
GRANT EXECUTE ON FUNCTION wecan.user_has_password(uuid) TO wecan_account_deletion;

-- Apple's refresh token is read to revoke WeCan's access at the request, then removed.
GRANT SELECT (provider_key, token_ciphertext), DELETE ON wecan.apple_refresh_tokens TO wecan_account_deletion;

-- The username of a deleted account stays unavailable for 90 days after completion.
GRANT SELECT (username, release_at), INSERT (username, release_at), UPDATE (release_at)
    ON wecan.username_holds TO wecan_account_deletion;

-- Deactivation (step 5B): the account is marked deactivated and reactivated in place, with nothing removed. The
-- choice to reactivate is made after a correct sign-in, used once, and removed with the account.
GRANT UPDATE (deactivated_at) ON wecan.users TO wecan_account_deletion;
GRANT SELECT (id, user_id, token_hash, credential_stamp, expires_at, used_at),
      INSERT (id, user_id, token_hash, credential_stamp, created_at, expires_at),
      UPDATE (used_at),
      DELETE
    ON wecan.reactivation_choices TO wecan_account_deletion;

-- Security events. The role cannot read, change or delete events.
GRANT INSERT (id, user_id, event_type, created_at) ON wecan.user_security_events TO wecan_account_deletion;

-- What staff told a person is removed when a deletion completes (step D10). Reports, restrictions and the record of
-- staff actions stay.
GRANT SELECT (user_id), DELETE ON wecan.account_notices TO wecan_account_deletion;
GRANT SELECT (user_id), DELETE ON wecan.name_requirements TO wecan_account_deletion;

-- Blocks in both directions are removed when a deletion completes (step D2). Reports stay for staff.
GRANT SELECT (blocker_id, blocked_id), DELETE ON wecan.blocks TO wecan_account_deletion;

-- Saved items are removed when a deletion completes (step D5).
GRANT SELECT (user_id), DELETE ON wecan.saved_items TO wecan_account_deletion;

-- Requests, connections and notifications of a person are removed when a deletion completes (step D3).
GRANT SELECT (low_id, high_id), DELETE ON wecan.connections TO wecan_account_deletion;
-- So are the choices that a person made about others, and those about them.
GRANT SELECT (user_id, other_id), DELETE ON wecan.people_choices TO wecan_account_deletion;
GRANT SELECT (recipient_id, actor_id), DELETE ON wecan.outbox_events TO wecan_account_deletion;
GRANT SELECT (user_id, actor_id), DELETE ON wecan.notifications TO wecan_account_deletion;

-- Activities a person hosted, and their part in those of others, are removed when a deletion completes (step D9).
GRANT SELECT (host_id), DELETE ON wecan.activities TO wecan_account_deletion;
GRANT SELECT (user_id), DELETE ON wecan.activity_members TO wecan_account_deletion;

-- Events of the person and their registrations are removed when a deletion completes (step D12).
GRANT SELECT (organizer_id), DELETE ON wecan.events TO wecan_account_deletion;
GRANT SELECT (user_id), DELETE ON wecan.event_registrations TO wecan_account_deletion;

-- Listings of the person are removed when a deletion completes (step D14).
GRANT SELECT (publisher_id), DELETE ON wecan.opportunities TO wecan_account_deletion;
GRANT SELECT (applicant_id), DELETE ON wecan.opportunity_applications TO wecan_account_deletion;

-- Drafts of communities, the person's part in communities and what they sent to staff are removed when a deletion
-- completes (step D11). An open community has another owner by then, or none.
GRANT SELECT (id, opened_at), DELETE ON wecan.communities TO wecan_account_deletion;
GRANT SELECT (community_id, user_id, role, invited_by), UPDATE (invited_by), DELETE
    ON wecan.community_members TO wecan_account_deletion;
GRANT SELECT (owner_id), DELETE ON wecan.content_checks TO wecan_account_deletion;
-- What the person wrote in communities is emptied, and its place stays (decision C27).
GRANT SELECT (author_id, created_at, deleted_at), UPDATE (author_id, text, deleted_at)
    ON wecan.community_posts, wecan.community_replies TO wecan_account_deletion;

-- Sessions and invitations of WE CAN NOW are removed when a deletion completes (step D8).
GRANT SELECT (user_id), DELETE ON wecan.now_sessions TO wecan_account_deletion;
GRANT SELECT (inviter_id), DELETE ON wecan.now_invitations TO wecan_account_deletion;

-- A person's messages lose their text and author when a deletion completes, and a chat goes with its last member (step
-- D4). The role cannot read a message.
GRANT SELECT (sender_id), UPDATE (sender_id, text, client_message_id) ON wecan.messages TO wecan_account_deletion;
GRANT SELECT (conversation_id, user_id), DELETE ON wecan.conversation_members TO wecan_account_deletion;
GRANT SELECT (id, kind, low_id, high_id), DELETE ON wecan.conversations TO wecan_account_deletion;

-- Photos are removed when a deletion completes, and a trigger has their files deleted (step D6).
GRANT EXECUTE ON FUNCTION wecan.forget_photos(uuid, timestamptz) TO wecan_account_deletion;

-- Phones and alert settings of the person are removed when a deletion completes (step D15).
GRANT SELECT (user_id), DELETE ON wecan.push_devices TO wecan_account_deletion;
GRANT SELECT (user_id), DELETE ON wecan.notification_settings TO wecan_account_deletion;

-- The account page (corrections, step 5): a short visit after the person proved who they are, their own restriction through
-- a function, and an appeal. The role cannot read restrictions or appeals.
GRANT SELECT (id, user_id, token_hash, credential_stamp, expires_at, used_at),
      INSERT (id, user_id, token_hash, credential_stamp, created_at, expires_at),
      UPDATE (used_at),
      DELETE
    ON wecan.account_page_visits TO wecan_account_deletion;
GRANT EXECUTE ON FUNCTION wecan.restriction_in_force(uuid) TO wecan_account_deletion;
GRANT EXECUTE ON FUNCTION wecan.send_appeal(uuid, uuid, text, timestamptz) TO wecan_account_deletion;
GRANT SELECT (user_id), DELETE ON wecan.appeals TO wecan_account_deletion;

-- The deletion of a banned account keeps keyed codes of its verified contacts for a limited time (corrections, step 6).
-- The first function answers only for a banned account. The role cannot read what is kept.
GRANT EXECUTE ON FUNCTION wecan.contacts_of_banned(uuid) TO wecan_account_deletion;
GRANT EXECUTE ON FUNCTION wecan.keep_ban_codes(uuid, smallint[], bytea[], timestamptz, timestamptz)
    TO wecan_account_deletion;
GRANT SELECT (user_id), DELETE ON wecan.sign_up_reviews TO wecan_account_deletion;

-- Everything a fitness band brought is removed when a deletion completes. The role cannot read any of it.
GRANT EXECUTE ON FUNCTION wecan.delete_band_data(uuid) TO wecan_account_deletion;

-- Least-privilege role for registration completion, the only operation that creates accounts.
-- Shared by the test cluster and the local database. Production grants must match.
-- Review every change here as a security change.
CREATE ROLE wecan_accounts LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_accounts;

-- The finished draft: locked, read, then removed together with its codes, credential and consent decisions.
-- UPDATE on verified_at and revoked_at exists only because row locks (FOR UPDATE) require an UPDATE privilege.
GRANT SELECT (id, method, destination, expires_at, verified_at, full_name, display_name, date_of_birth, username,
              login_provider, provider_key, provider_email),
      UPDATE (verified_at), DELETE
    ON wecan.pending_registrations TO wecan_accounts;
GRANT SELECT (id, pending_registration_id, issued_at, expires_at, revoked_at), UPDATE (revoked_at)
    ON wecan.registration_tokens TO wecan_accounts;
GRANT SELECT (pending_registration_id, consent_document_id, action, recorded_at)
    ON wecan.pending_registration_consents TO wecan_accounts;

-- New accounts through ASP.NET Identity. Identity reads the columns it maps when checking for duplicates.
GRANT SELECT (id, username, normalized_username, email, normalized_email, email_confirmed, phone_number,
              phone_number_confirmed, password_hash, security_stamp, concurrency_stamp, two_factor_enabled,
              lockout_end, lockout_enabled, access_failed_count, status),
      INSERT (id, username, normalized_username, email, normalized_email, email_confirmed, phone_number,
              phone_number_confirmed, password_hash, security_stamp, concurrency_stamp, two_factor_enabled,
              lockout_end, lockout_enabled, access_failed_count, status)
    ON wecan.users TO wecan_accounts;
GRANT SELECT (user_id, display_name, full_name, date_of_birth), INSERT ON wecan.user_profiles TO wecan_accounts;
GRANT SELECT (id, user_id, consent_document_id, action, recorded_at), INSERT ON wecan.user_consents
    TO wecan_accounts;

-- Read by the deferred check_new_registration trigger, which runs with the inserting role's privileges.
GRANT SELECT (issuer, display_name, is_suspended) ON wecan.users TO wecan_accounts;
GRANT SELECT (user_id) ON wecan.user_logins TO wecan_accounts;

-- A Google or Apple sign-up links its provider identity to the new account in the same transaction (step 4A).
-- The unique keys of user_logins decide a race for one identity.
GRANT SELECT (login_provider, provider_key), INSERT (login_provider, provider_key, provider_display_name, user_id)
    ON wecan.user_logins TO wecan_accounts;
GRANT SELECT ON wecan.consent_documents TO wecan_accounts;
GRANT SELECT (username, release_at) ON wecan.username_holds TO wecan_accounts;

-- The account-created security event. The role cannot read, change or delete events.
GRANT INSERT (id, user_id, event_type, created_at) ON wecan.user_security_events TO wecan_accounts;

-- Coming back after a ban (corrections, step 6). The role asks with keyed codes and learns whether they match. It cannot
-- read the codes, the bans or the reviews.
GRANT EXECUTE ON FUNCTION wecan.ban_match(smallint[], bytea[], timestamptz, timestamptz) TO wecan_accounts;
GRANT EXECUTE ON FUNCTION wecan.ask_sign_up_review(uuid, smallint[], bytea[], text, timestamptz, timestamptz)
    TO wecan_accounts;
GRANT EXECUTE ON FUNCTION wecan.note_banned_number(uuid, uuid, uuid, timestamptz) TO wecan_accounts;

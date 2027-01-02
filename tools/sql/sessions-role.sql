-- Least-privilege role for device sessions (login step 2C). Shared by the test cluster and the local database.
-- Production grants must match. Review every change here as a security change.

-- wecan_sessions admits a signed-in device under the five-device limit, ends sessions, renews them on refresh
-- and notes when a person confirmed who they are.
-- It reads an account's status but cannot change accounts, reads only the status of token authorizations, and never
-- sees token material. It may add security events but never read them back.
CREATE ROLE wecan_sessions LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_sessions;
-- The security stamp is compared, never changed, so a sign-in checked before a password reset cannot finish after it.
GRANT SELECT (id, status, security_stamp) ON wecan.users TO wecan_sessions;
GRANT SELECT (id, status) ON wecan.openiddict_authorizations TO wecan_sessions;
GRANT SELECT (id, user_id, authorization_id, device_label, created_at, last_seen_at, expires_at, revoked_at,
              confirmed_at),
    INSERT (id, user_id, authorization_id, device_label, created_at, last_seen_at, expires_at),
    UPDATE (last_seen_at, revoked_at, confirmed_at)
    ON wecan.user_sessions TO wecan_sessions;
GRANT SELECT (id, user_id, token_hash, expires_at, used_at, credential_stamp),
    INSERT (id, user_id, token_hash, created_at, expires_at, credential_stamp),
    UPDATE (used_at)
    ON wecan.session_selections TO wecan_sessions;
-- Confirming who is using a session: one row from the app's request to the code it redeems.
GRANT SELECT (id, session_id, confirmation_verifier, credential_stamp, expires_at, approved_at, code_verifier,
              code_challenge, code_expires_at, used_at),
    INSERT (id, session_id, confirmation_verifier, credential_stamp, created_at, expires_at),
    UPDATE (approved_at, code_verifier, code_challenge, code_expires_at, used_at)
    ON wecan.session_confirmations TO wecan_sessions;
GRANT INSERT (id, user_id, event_type, created_at) ON wecan.user_security_events TO wecan_sessions;

-- Least-privilege role for password reset (step 3D). Its connection string is ConnectionStrings:WeCanPasswordReset.
--
-- It can count sends and store codes for a contact, find the active account with that confirmed contact, change
-- only that account's password columns, end its reset tokens and codes, and end its device sessions. It cannot
-- read profiles, create or delete accounts, or read any other column of the account.
CREATE ROLE wecan_password_reset LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_password_reset;

GRANT SELECT (id, email, normalized_email, email_confirmed, phone_number, phone_number_confirmed, status),
      UPDATE (password_hash, security_stamp, concurrency_stamp)
    ON wecan.users TO wecan_password_reset;

GRANT SELECT (destination_key, sent_at), INSERT (id, destination_key, sent_at)
    ON wecan.verification_sends TO wecan_password_reset;
GRANT SELECT (id, user_id, purpose, code_verifier, expires_at, failed_attempts, invalidated_at),
      INSERT (id, user_id, purpose, destination_key, code_verifier, created_at, expires_at),
      UPDATE (failed_attempts, invalidated_at)
    ON wecan.verification_challenges TO wecan_password_reset;
GRANT SELECT (id, user_id, token_verifier, issued_at, expires_at, revoked_at),
      INSERT (id, user_id, token_verifier, issued_at, expires_at),
      UPDATE (revoked_at)
    ON wecan.password_reset_tokens TO wecan_password_reset;

GRANT SELECT (user_id, authorization_id, revoked_at), UPDATE (revoked_at)
    ON wecan.user_sessions TO wecan_password_reset;
GRANT INSERT (id, user_id, event_type, created_at) ON wecan.user_security_events TO wecan_password_reset;

-- Least-privilege role for password sign-in (login step 2B). Shared by the test cluster and the local database.
-- Production grants must match. Review every change here as a security change.

-- wecan_signin checks a password for a verified email address or phone number. It reads only the columns that check needs and
-- cannot change any account: not the password, the status or the lockout counters. It may add security events but
-- never read them back.
CREATE ROLE wecan_signin LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_signin;
-- security_stamp is read with the password, so the session starts only if no password reset happened in between.
GRANT SELECT (id, normalized_email, email_confirmed, phone_number, phone_number_confirmed, password_hash, status,
              security_stamp)
    ON wecan.users TO wecan_signin;
GRANT INSERT (id, user_id, event_type, created_at) ON wecan.user_security_events TO wecan_signin;

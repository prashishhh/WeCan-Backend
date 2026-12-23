-- Least-privilege role for the registration cleanup job. It reads deadlines and deletes expired rows; it can
-- read no address, name, code verifier, token verifier or account data. Shared by the test cluster and the local
-- database. Production grants must match. Review every change here as a security change.
CREATE ROLE wecan_cleanup LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_cleanup;

-- Deleting a draft removes its codes, tokens and consent decisions through ON DELETE CASCADE.
GRANT SELECT (id, expires_at), DELETE ON wecan.pending_registrations TO wecan_cleanup;
GRANT SELECT (id, expires_at), DELETE ON wecan.registration_tokens TO wecan_cleanup;
GRANT SELECT (id, pending_registration_id, expires_at), DELETE ON wecan.verification_challenges TO wecan_cleanup;
GRANT SELECT (id, sent_at), DELETE ON wecan.verification_sends TO wecan_cleanup;
GRANT SELECT (key_verifier, expires_at), DELETE ON wecan.registration_idempotency TO wecan_cleanup;

-- Security events are kept for 180 days. Only this role may delete them.
GRANT SELECT (id, created_at), DELETE ON wecan.user_security_events TO wecan_cleanup;

-- Finished rate-limit windows.
GRANT SELECT (key_verifier, window_end), DELETE ON wecan.rate_limit_counters TO wecan_cleanup;

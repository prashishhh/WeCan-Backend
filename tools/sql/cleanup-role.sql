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

-- Device sessions (login step 2C): sessions are removed 30 days after they ended, and session selections once they
-- expire. The role cannot read which device or authorization a session belonged to.
GRANT SELECT (id, last_seen_at, expires_at, revoked_at), DELETE ON wecan.user_sessions TO wecan_cleanup;
GRANT SELECT (id, expires_at), DELETE ON wecan.session_selections TO wecan_cleanup;
-- Confirmations of who is using a session, once expired. The role cannot read which session one belonged to.
GRANT SELECT (id, expires_at), DELETE ON wecan.session_confirmations TO wecan_cleanup;

-- Expired password reset tokens (step 3D). The role cannot read which account a token belonged to.
GRANT SELECT (id, expires_at), DELETE ON wecan.password_reset_tokens TO wecan_cleanup;

-- Provider sign-in tickets and sign-up handoff codes (step 4A), once expired. The role cannot read which identity,
-- address or draft they belonged to.
GRANT SELECT (id, expires_at), DELETE ON wecan.external_sign_in_tickets TO wecan_cleanup;
GRANT SELECT (id, expires_at), DELETE ON wecan.registration_handoffs TO wecan_cleanup;
GRANT SELECT (id, expires_at), DELETE ON wecan.provider_link_offers TO wecan_cleanup;

-- Account deletion (step 5A): cancel choices once expired, and Apple tokens of identities that never became linked
-- to an account. The role cannot read the tokens themselves.
GRANT SELECT (id, expires_at), DELETE ON wecan.deletion_cancellations TO wecan_cleanup;
GRANT SELECT (id, expires_at), DELETE ON wecan.account_page_visits TO wecan_cleanup;

-- Account deactivation (step 5B): reactivation choices once expired.
GRANT SELECT (id, expires_at), DELETE ON wecan.reactivation_choices TO wecan_cleanup;
GRANT SELECT (provider_key, updated_at), DELETE ON wecan.apple_refresh_tokens TO wecan_cleanup;
GRANT SELECT (login_provider, provider_key) ON wecan.user_logins TO wecan_cleanup;

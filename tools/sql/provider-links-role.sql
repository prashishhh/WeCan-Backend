-- Least-privilege role for linking and unlinking Google or Apple on an existing account (step 4C). Its connection
-- string is ConnectionStrings:WeCanProviderLinks. Shared by the test cluster and the local database. Production
-- grants must match. Review every change here as a security change.
--
-- It can accept a link offer after a correct password, list an account's sign-in methods and remove a provider link
-- from a recently signed-in session. It cannot read passwords or profiles, create accounts, start sessions or change
-- any other account column. Whether an account has a password is answered by a function that never returns the hash.
CREATE ROLE wecan_provider_links LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_provider_links;

-- Link offers are created by the external sign-in role and ended here, once.
GRANT SELECT (id, offer_verifier, request_binding, login_provider, provider_key, email_lookup, expires_at, used_at),
      UPDATE (used_at)
    ON wecan.provider_link_offers TO wecan_provider_links;

-- Linked identities: added after a correct password, listed, and removed from a recent session.
GRANT SELECT (login_provider, provider_key, user_id),
      INSERT (login_provider, provider_key, provider_display_name, user_id),
      DELETE
    ON wecan.user_logins TO wecan_provider_links;

-- The account must be active and still have the address the offer matched. Its email is read only to send the
-- link and unlink notices.
GRANT SELECT (id, status, email, normalized_email) ON wecan.users TO wecan_provider_links;
GRANT EXECUTE ON FUNCTION wecan.user_has_password(uuid) TO wecan_provider_links;

-- Unlinking needs a session that signed in or was confirmed within the last few minutes.
GRANT SELECT (id, user_id, created_at, expires_at, revoked_at, confirmed_at) ON wecan.user_sessions TO wecan_provider_links;

-- Security events. The role cannot read, change or delete events.
GRANT INSERT (id, user_id, event_type, created_at) ON wecan.user_security_events TO wecan_provider_links;

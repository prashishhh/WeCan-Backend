-- Least-privilege role for Google and Apple sign-in (step 4A). Its connection string is
-- ConnectionStrings:WeCanExternalSignIn. Shared by the test cluster and the local database. Production grants must
-- match. Review every change here as a security change.
--
-- It can carry a provider sign-in from the callback to the authorization request, find the account linked to a
-- provider identity, check whether a verified provider address already belongs to an account, and start or resume a
-- provider sign-up draft that the app takes over with a one-time code. It cannot read passwords, profiles or any
-- other account column, link an identity to an account, or create accounts: completion does that, on its own role.
CREATE ROLE wecan_external_signin LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_external_signin;

-- Single-use tickets from the provider callback to the authorization request.
GRANT SELECT (id, ticket_verifier, request_binding, login_provider, provider_key, email, expires_at, used_at),
      INSERT (id, ticket_verifier, request_binding, login_provider, provider_key, email, created_at, expires_at),
      UPDATE (used_at)
    ON wecan.external_sign_in_tickets TO wecan_external_signin;

-- Linked identities are read, never written: linking happens at account creation, on the accounts role.
GRANT SELECT (login_provider, provider_key, user_id) ON wecan.user_logins TO wecan_external_signin;
-- A verified provider address that already belongs to an account is never linked to it by email.
GRANT SELECT (id, normalized_email) ON wecan.users TO wecan_external_signin;

-- Provider drafts: started verified, resumed by identity. UPDATE (provider_email) also allows the row lock that
-- serializes two sign-ins of one identity. Expired drafts of the identity are removed only through the function
-- below, never with a plain DELETE.
GRANT SELECT (id, method, login_provider, provider_key, expires_at, verified_at),
      INSERT (id, method, login_provider, provider_key, provider_email, created_at, expires_at, verified_at),
      UPDATE (provider_email)
    ON wecan.pending_registrations TO wecan_external_signin;
GRANT EXECUTE ON FUNCTION wecan.remove_expired_provider_draft(text, text, timestamptz) TO wecan_external_signin;

-- One-time codes the app exchanges for a registration token, bound to its PKCE challenge.
GRANT SELECT (id, pending_registration_id, code_verifier, code_challenge, expires_at, used_at),
      INSERT (id, pending_registration_id, code_verifier, code_challenge, created_at, expires_at),
      UPDATE (used_at)
    ON wecan.registration_handoffs TO wecan_external_signin;

-- Registration tokens for the provider draft, issued and replaced like those of a verified code.
GRANT SELECT (id, pending_registration_id, revoked_at, issued_at),
      INSERT (id, pending_registration_id, token_verifier, issued_at, expires_at),
      UPDATE (revoked_at)
    ON wecan.registration_tokens TO wecan_external_signin;

-- Security events. The role cannot read, change or delete events.
GRANT INSERT (id, user_id, event_type, created_at) ON wecan.user_security_events TO wecan_external_signin;

-- Link offers (step 4C): when a verified provider address already belongs to an account, the sign-in page offers to
-- link the identity after that account's password. Only created here; the provider links role ends them.
GRANT INSERT (id, offer_verifier, request_binding, login_provider, provider_key, email_lookup, created_at, expires_at)
    ON wecan.provider_link_offers TO wecan_external_signin;

-- Apple's refresh token (step 5A), encrypted by the server, stored or replaced at each Apple sign-in so that WeCan's
-- access can be revoked when the account is deleted. The role cannot read stored tokens back.
GRANT SELECT (provider_key), INSERT (provider_key, token_ciphertext, updated_at), UPDATE (token_ciphertext, updated_at)
    ON wecan.apple_refresh_tokens TO wecan_external_signin;

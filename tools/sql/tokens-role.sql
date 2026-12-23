-- Least-privilege roles for the OpenIddict authorization server (decision 0003). Shared by the test cluster and the
-- local database. Production grants must match. Review every change here as a security change.

-- wecan_tokens serves sign-in and token requests. It reads the registered clients and scopes, which it cannot
-- change, and manages authorizations and token entries. It has no access to accounts or registration data.
CREATE ROLE wecan_tokens LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_tokens;
GRANT SELECT ON wecan.openiddict_applications, wecan.openiddict_scopes TO wecan_tokens;
GRANT SELECT, INSERT, UPDATE, DELETE ON wecan.openiddict_authorizations, wecan.openiddict_tokens TO wecan_tokens;

-- wecan_token_clients registers the app client and its scopes when the API starts, from reviewed configuration. It is
-- kept apart from wecan_tokens so that a fault in request handling cannot add a redirect address to the client.
-- OpenIddict reads a row before updating it and removes nothing, so the role cannot delete.
CREATE ROLE wecan_token_clients LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_token_clients;
GRANT SELECT, INSERT, UPDATE ON wecan.openiddict_applications, wecan.openiddict_scopes TO wecan_token_clients;

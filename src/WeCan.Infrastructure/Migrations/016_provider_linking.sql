-- Linking Google or Apple to an existing account (step 4C). A provider identity is never linked by email address:
-- when its verified address already belongs to an account, the sign-in page offers to link it once the person signs
-- in to that account with its password. The offer carries the identity from the provider's sign-in to that password
-- sign-in, in the same browser and for the same authorization request.
--
-- The browser holds the random offer in a short-lived cookie; only a keyed verifier is stored. request_binding is a
-- digest of the authorization request (client, return address, state and PKCE challenge), so an offer works only
-- for that request, once. email_lookup is the normalized address that matched, which the password's account must
-- still have when the offer is accepted.
CREATE TABLE wecan.provider_link_offers (
    id uuid PRIMARY KEY,
    offer_verifier bytea NOT NULL UNIQUE CHECK (length(offer_verifier) = 32),
    request_binding bytea NOT NULL CHECK (length(request_binding) = 32),
    login_provider text COLLATE "C" NOT NULL CHECK (login_provider IN ('Google', 'Apple')),
    provider_key text COLLATE "C" NOT NULL CHECK (length(provider_key) BETWEEN 1 AND 255),
    email_lookup text NOT NULL CHECK (length(email_lookup) BETWEEN 3 AND 256),
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL
        CHECK (expires_at > created_at AND expires_at <= created_at + interval '5 minutes'),
    used_at timestamptz CHECK (used_at >= created_at)
);
CREATE INDEX provider_link_offers_expiry_idx ON wecan.provider_link_offers(expires_at);

-- Whether an account has a password, without granting any role the hash itself. Unlinking a provider is refused
-- when it is the account's only way to sign in.
CREATE FUNCTION wecan.user_has_password(account uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (SELECT FROM wecan.users WHERE id = account AND password_hash IS NOT NULL)
$$;

REVOKE ALL ON FUNCTION wecan.user_has_password(uuid) FROM PUBLIC;

# Login 4C — link Google or Apple to an existing account

Step 4C lets a person who signed up with an email address and password also sign in with Google or Apple, and lets the app show and remove those links. It follows [decision 0003](../../decisions/0003-token-issuance.md) and the coding standard's rule for linking: recent authentication before linking or unlinking, control of the new identity, never a merge by matching email addresses, and never the removal of the last way to sign in.

## Operations

| Operation | Route | Who calls it | Answer |
| --- | --- | --- | --- |
| GetSignInPage (existing) | `GET /connect/authorize` after a provider sign-in whose address is in use | The browser | The sign-in page with an offer to link, and the offer cookie |
| SignIn (existing) | `POST /connect/authorize` with the password, while the browser holds the offer | The sign-in page | As always; the provider is linked first when the offer qualifies |
| ListSignInMethods | `GET /api/v1/account/sign-in-methods` | The app, scope `sign-in-methods:manage` | 200 `{"password": true, "providers": ["google"]}` |
| UnlinkSignInMethod | `DELETE /api/v1/account/sign-in-methods/{provider}` | The app, scope `sign-in-methods:manage` | 204 |
| AddPassword | `POST /api/v1/account/sign-in-methods/password` | The app, scope `sign-in-methods:manage` | 204, see [ADD_PASSWORD.md](ADD_PASSWORD.md) |

Every route here answers 404 while the token server is off. The app must ask for `sign-in-methods:manage` in its authorization request to use the two API operations; a token without it gets 403.

## Linking at sign-in

1. **Provider sign-in finds the address in use.** A Google or Apple identity that is linked to no account brings a verified address that an account already has ([GOOGLE_SIGN_IN.md](GOOGLE_SIGN_IN.md)). Nothing is linked. The server stores a link offer and shows the sign-in page: "A WeCan account already uses this Google account's email. To link Google to it, sign in to it now with its email or phone number and password." The address itself is never shown, so the page reveals nothing the person did not already prove to Google.
2. **The offer.** Random, single-use, valid 5 minutes. Only a keyed verifier (HMAC with Registration:VerificationKey) is stored, with the provider, the subject and the normalized address that matched. The random value travels in an HTTP-only cookie `__Host-wecan-link` (Secure, SameSite=Lax, path `/`). It is bound to a digest of the authorization request's client, return address, state and PKCE challenge, because the password form posts the request's parameters in the body rather than the query string.
3. **The password.** On the next sign-in post from that browser, after the usual limits and a correct password for an active account, the offer is ended and the identity linked, in one transaction, when all of these hold:
   - the offer is live, unused and for this authorization request;
   - the account still has the address the offer matched (so another account's password links nothing);
   - the identity is linked to no account, and the account has no link for that provider yet.

   The sign-in then continues as usual: device admission, the five-device choice, the new-device email. The account's email gets a notice that the provider was linked. A wrong password keeps the offer for another try while it lives; any other answer to the password ends it and removes the cookie.
4. **Afterwards.** The provider signs in to the account directly, like an identity linked at sign-up.

| Case | Result |
| --- | --- |
| Password of another account | That account signs in; nothing is linked; the offer is ended |
| Offer from another browser (no cookie) | Ordinary sign-in; nothing is linked |
| Offer brought to another authorization request | Ordinary sign-in; nothing is linked; the offer is ended |
| Offer replayed after use, or older than 5 minutes | Ordinary sign-in; nothing is linked |
| Account already has a link for that provider | The existing link stays; nothing is replaced |
| Suspended account | 403 as always; nothing is linked |

## Listing and removing links

`GET /api/v1/account/sign-in-methods` returns whether the account has a password and which providers are linked, `google` then `apple`. Provider identifiers and addresses are never returned.

`DELETE /api/v1/account/sign-in-methods/google` (or `apple`) removes the link, when:

- the device making the request signed in or was confirmed within the last 10 minutes, otherwise 403 `recent_sign_in_required`, and the app [confirms who the person is](SESSION_CONFIRMATION.md) first. A stolen access or refresh token of an older session cannot remove a sign-in method;
- the account keeps another way to sign in, its password or another provider, otherwise 409 `last_sign_in_method`. An account made with Google keeps Google until it has a password, which the app can add ([ADD_PASSWORD.md](ADD_PASSWORD.md)).

A provider that is not linked, or any other name, returns 404. Devices stay signed in, and the account's email, if it has one, gets a notice. Two changes to one account run one after the other under an advisory lock, so two removals at once cannot leave the account without a way to sign in.

## Data

Migration `016_provider_linking.sql`:

- `provider_link_offers`: keyed verifier, request digest, provider, subject, normalized address, at most 5 minutes, `used_at`. Cleanup deletes expired offers an hour after they expire ([CLEANUP.md](../registration/CLEANUP.md)).
- `wecan.user_has_password(uuid)`: a SECURITY DEFINER function that answers whether an account has a password without granting any role the hash.

Security events, with no identifier or address: `login.provider_linked`, `login.provider_unlinked` and `login.sign_in_method_notified`.

## Database role

The new role `wecan_provider_links` in [tools/sql/provider-links-role.sql](../../../tools/sql/provider-links-role.sql), connected through ConnectionStrings__WeCanProviderLinks, which the API requires while the token server is on. It ends link offers, adds, lists and removes an account's provider links, reads only the status and address of accounts and the sign-in and confirmation times of sessions, and adds events. It cannot read password hashes, create offers or accounts, or change accounts or sessions. The external sign-in role may now also create offers, and the cleanup role delete expired ones. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts all of this, and that only the accounts and provider links roles write links.

Existing databases need these grants after migration 016 (the scripts in `tools/sql` already hold them for new databases):

```sql
GRANT INSERT (id, offer_verifier, request_binding, login_provider, provider_key, email_lookup, created_at, expires_at)
    ON wecan.provider_link_offers TO wecan_external_signin;
GRANT SELECT (id, expires_at), DELETE ON wecan.provider_link_offers TO wecan_cleanup;
```

## Local testing

After pulling, run `bash tools/local-db.sh reset`: it applies migration 016, creates the role and adds ConnectionStrings__WeCanProviderLinks to `.env` without changing other values. With Google set up, sign up with email and password, then choose "Continue with Google" with a Google account that has the same address: the page offers the link, and the password completes it.

## Later

- Linking a provider from the app's settings screen, without going through sign-in, needs a browser round trip from the app and waits for the Flutter app.

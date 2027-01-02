-- Exercise storage constraints in the disposable cluster without leaving test data.
BEGIN;
INSERT INTO wecan.consent_documents VALUES (gen_random_uuid(), 'marketing', '1', 'https://example.invalid', now(), false);
SET LOCAL ROLE wecan_writer;
DO $$
DECLARE
    alice uuid := '00000000-0000-0000-0000-000000000001';
    bob uuid := '00000000-0000-0000-0000-000000000002';
    draft uuid := gen_random_uuid();
    device uuid := gen_random_uuid();
    document uuid := gen_random_uuid();
BEGIN
    IF (SELECT count(*) FROM wecan.users u JOIN wecan.user_profiles p ON p.user_id = u.id
        WHERE p.display_name = u.display_name AND p.full_name IS NULL AND p.date_of_birth IS NULL
        AND u.status = CASE WHEN u.is_suspended THEN 2 ELSE 1 END AND u.username IS NULL
        AND NOT u.email_confirmed AND NOT u.phone_number_confirmed) <> 4 THEN
        RAISE EXCEPTION 'Legacy account backfill mismatch';
    END IF;

    BEGIN
        UPDATE wecan.users SET phone_number = '+12025550101' WHERE id = alice;
        RAISE EXCEPTION 'Unverified contact accepted';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
    UPDATE wecan.users SET phone_number = '+12025550101', phone_number_confirmed = true WHERE id = alice;
    BEGIN
        UPDATE wecan.users SET phone_number = '+12025550101', phone_number_confirmed = true WHERE id = bob;
        RAISE EXCEPTION 'Duplicate phone accepted';
    EXCEPTION WHEN unique_violation THEN NULL;
    END;

    INSERT INTO wecan.user_logins VALUES ('Apple', 'synthetic', NULL, alice);
    BEGIN
        INSERT INTO wecan.user_logins VALUES ('Apple', 'synthetic', NULL, bob);
        RAISE EXCEPTION 'Provider link reassigned';
    EXCEPTION WHEN unique_violation THEN NULL;
    END;
    BEGIN
        INSERT INTO wecan.user_logins VALUES ('Apple', 'second', NULL, alice);
        RAISE EXCEPTION 'Multiple identities from one provider accepted';
    EXCEPTION WHEN unique_violation THEN NULL;
    END;

    INSERT INTO wecan.pending_registrations (id, method, destination, created_at, expires_at)
    VALUES (draft, 1, 'draft@example.invalid', now(), now() + interval '24 hours');
    INSERT INTO wecan.verification_challenges
        (id, pending_registration_id, purpose, destination_key, code_verifier, created_at, expires_at)
    VALUES (gen_random_uuid(), draft, 1, 'test', 'synthetic', now(), now() + interval '5 minutes');
    BEGIN
        UPDATE wecan.verification_challenges SET user_id = alice WHERE pending_registration_id = draft;
        RAISE EXCEPTION 'Mixed challenge owners accepted';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
    DELETE FROM wecan.pending_registrations WHERE id = draft;
    IF EXISTS (SELECT FROM wecan.verification_challenges WHERE pending_registration_id = draft) THEN
        RAISE EXCEPTION 'Draft challenge not removed';
    END IF;

    INSERT INTO wecan.user_sessions VALUES (device, alice, 'test', now(), now(), now() + interval '1 day', NULL);
    BEGIN
        INSERT INTO wecan.user_security_events VALUES (gen_random_uuid(), bob, device, 'test', now());
        RAISE EXCEPTION 'Event linked to another account session';
    EXCEPTION WHEN foreign_key_violation THEN NULL;
    END;
    SELECT id INTO STRICT document FROM wecan.consent_documents WHERE document_type = 'marketing' AND version = '1';
    INSERT INTO wecan.user_consents VALUES (gen_random_uuid(), alice, document, 1, now()),
        (gen_random_uuid(), alice, document, 4, now());
    INSERT INTO wecan.user_security_events VALUES (gen_random_uuid(), alice, device, 'test', now());
    BEGIN
        UPDATE wecan.user_consents SET action = 3 WHERE user_id = alice;
        RAISE EXCEPTION 'Consent history can be rewritten';
    EXCEPTION WHEN insufficient_privilege THEN NULL;
    END;
    BEGIN
        DELETE FROM wecan.user_security_events WHERE user_id = alice;
        RAISE EXCEPTION 'Audit history can be deleted';
    EXCEPTION WHEN insufficient_privilege THEN NULL;
    END;
    UPDATE wecan.users SET status = 3, deactivated_at = now() WHERE id = alice;
    UPDATE wecan.user_profiles SET display_name = 'Changed' WHERE user_id = alice;
    IF NOT EXISTS (SELECT FROM wecan.users WHERE id = alice AND is_suspended AND display_name = 'Changed') THEN
        RAISE EXCEPTION 'Rollback reader would see stale data';
    END IF;
    BEGIN
        UPDATE wecan.users SET is_suspended = false WHERE id = alice;
        RAISE EXCEPTION 'Legacy flag override accepted';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
    BEGIN
        UPDATE wecan.users SET display_name = 'Stale' WHERE id = alice;
        RAISE EXCEPTION 'Legacy name override accepted';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
END $$;
-- A superseded policy, a scheduled version and policies outside registration must stay hidden.
RESET ROLE;
INSERT INTO wecan.consent_documents VALUES
    (gen_random_uuid(), 'marketing', 'old', 'https://example.invalid/old', now() - interval '1 day', false);

-- The closure function must reject an unrelated credential even when both drafts are live.
INSERT INTO wecan.pending_registrations (id, method, destination, created_at, expires_at, verified_at)
SELECT id, 1, 'synthetic@example.invalid', now(), now() + interval '24 hours', now()
FROM (VALUES ('00000000-0000-0000-0000-000000000010'::uuid),
             ('00000000-0000-0000-0000-000000000011'::uuid)) AS drafts(id);
INSERT INTO wecan.registration_tokens (id, pending_registration_id, token_verifier, issued_at, expires_at)
VALUES ('00000000-0000-0000-0000-000000000012', '00000000-0000-0000-0000-000000000010',
        decode(repeat('ab', 32), 'hex'), now(), now() + interval '30 minutes');

-- A credential that expired by the database clock must stay unusable even with an earlier caller instant.
INSERT INTO wecan.pending_registrations (id, method, destination, created_at, expires_at, verified_at)
VALUES ('00000000-0000-0000-0000-000000000013', 1, 'synthetic@example.invalid', now() - interval '2 hours',
        now() + interval '22 hours', now() - interval '2 hours');
INSERT INTO wecan.registration_tokens (id, pending_registration_id, token_verifier, issued_at, expires_at)
VALUES ('00000000-0000-0000-0000-000000000014', '00000000-0000-0000-0000-000000000013',
        decode(repeat('cd', 32), 'hex'), now() - interval '1 hour', now() - interval '30 minutes');

-- Registration may edit draft fields only. Test the same grants used by the local API.
SET LOCAL ROLE wecan_registration;
DO $$
BEGIN
    IF wecan.close_ineligible_registration('00000000-0000-0000-0000-000000000011',
                                          '00000000-0000-0000-0000-000000000012', now())
       OR wecan.close_ineligible_registration('00000000-0000-0000-0000-000000000010',
                                             '00000000-0000-0000-0000-000000000012', now() + interval '30 minutes')
       OR wecan.close_ineligible_registration('00000000-0000-0000-0000-000000000013',
                                             '00000000-0000-0000-0000-000000000014', now() - interval '45 minutes') THEN
        RAISE EXCEPTION 'Closure accepted a mismatched or expired credential';
    END IF;
    IF has_column_privilege('wecan.users', 'password_hash', 'SELECT')
       OR has_column_privilege('wecan.users', 'username', 'UPDATE')
       OR has_column_privilege('wecan.pending_registrations', 'expires_at', 'UPDATE')
       OR has_column_privilege('wecan.registration_tokens', 'expires_at', 'UPDATE')
       OR has_table_privilege('wecan.username_holds', 'INSERT')
       OR has_table_privilege('wecan.pending_registrations', 'DELETE')
       OR has_table_privilege('wecan.consent_documents', 'SELECT')
       OR has_column_privilege('wecan.consent_documents', 'is_material', 'SELECT')
       OR has_table_privilege('wecan.registration_document_versions', 'UPDATE')
       OR has_table_privilege('wecan.user_consents', 'INSERT')
       OR has_table_privilege('wecan.current_registration_documents', 'UPDATE')
       OR has_function_privilege('wecan_reader',
            'wecan.close_ineligible_registration(uuid,uuid,timestamptz)', 'EXECUTE') THEN
        RAISE EXCEPTION 'Registration role has excessive privileges';
    END IF;
    IF (SELECT count(*) FROM wecan.current_registration_documents) <> 3
       OR NOT EXISTS (SELECT FROM wecan.current_registration_documents
                      WHERE document_type = 'marketing' AND version = '1') THEN
        RAISE EXCEPTION 'Registration document publication filter failed';
    END IF;
END $$;
ROLLBACK;

-- Account creation may create accounts and remove finished drafts, never edit accounts, drafts or credentials.
BEGIN;
SET LOCAL ROLE wecan_accounts;
DO $$
BEGIN
    IF has_table_privilege('wecan.users', 'UPDATE') OR has_table_privilege('wecan.users', 'DELETE')
       OR has_column_privilege('wecan.users', 'username', 'UPDATE')
       OR has_column_privilege('wecan.users', 'password_hash', 'UPDATE')
       OR has_table_privilege('wecan.user_consents', 'UPDATE') OR has_table_privilege('wecan.user_consents', 'DELETE')
       OR has_table_privilege('wecan.user_profiles', 'UPDATE')
       OR has_table_privilege('wecan.pending_registrations', 'INSERT')
       OR has_column_privilege('wecan.pending_registrations', 'full_name', 'UPDATE')
       OR has_column_privilege('wecan.pending_registrations', 'expires_at', 'UPDATE')
       OR has_column_privilege('wecan.registration_tokens', 'token_verifier', 'SELECT')
       OR has_column_privilege('wecan.password_reset_tokens', 'token_verifier', 'SELECT')
       OR has_column_privilege('wecan.password_reset_tokens', 'user_id', 'SELECT')
       OR has_table_privilege('wecan.registration_tokens', 'INSERT')
       OR has_table_privilege('wecan.pending_registration_consents', 'INSERT')
       OR has_table_privilege('wecan.verification_challenges', 'SELECT')
       OR has_table_privilege('wecan.registration_idempotency', 'SELECT')
       OR has_table_privilege('wecan.username_holds', 'INSERT')
       OR has_table_privilege('wecan.consent_documents', 'INSERT')
       OR has_function_privilege('wecan.close_ineligible_registration(uuid,uuid,timestamptz)', 'EXECUTE') THEN
        RAISE EXCEPTION 'Account creation role has excessive privileges';
    END IF;
    IF NOT has_table_privilege('wecan.pending_registrations', 'DELETE')
       OR NOT has_table_privilege('wecan.user_profiles', 'INSERT')
       OR NOT has_table_privilege('wecan.user_consents', 'INSERT')
       OR NOT has_column_privilege('wecan.users', 'password_hash', 'INSERT') THEN
        RAISE EXCEPTION 'Account creation role is missing a required privilege';
    END IF;
END $$;
ROLLBACK;

-- Cleanup may read deadlines and delete expired rows only. It can never read personal data or change a row.
BEGIN;
SET LOCAL ROLE wecan_cleanup;
DO $$
BEGIN
    IF has_column_privilege('wecan.pending_registrations', 'destination', 'SELECT')
       OR has_column_privilege('wecan.pending_registrations', 'full_name', 'SELECT')
       OR has_column_privilege('wecan.pending_registrations', 'date_of_birth', 'SELECT')
       OR has_column_privilege('wecan.verification_challenges', 'code_verifier', 'SELECT')
       OR has_column_privilege('wecan.verification_challenges', 'destination_key', 'SELECT')
       OR has_column_privilege('wecan.verification_sends', 'destination_key', 'SELECT')
       OR has_column_privilege('wecan.registration_tokens', 'token_verifier', 'SELECT')
       OR has_column_privilege('wecan.password_reset_tokens', 'token_verifier', 'SELECT')
       OR has_column_privilege('wecan.password_reset_tokens', 'user_id', 'SELECT')
       OR has_column_privilege('wecan.user_security_events', 'event_type', 'SELECT')
       OR has_column_privilege('wecan.user_security_events', 'user_id', 'SELECT')
       OR has_table_privilege('wecan.users', 'SELECT') OR has_table_privilege('wecan.users', 'DELETE')
       OR has_table_privilege('wecan.user_consents', 'DELETE')
       OR has_table_privilege('wecan.pending_registration_consents', 'DELETE')
       OR has_table_privilege('wecan.username_holds', 'DELETE')
       OR has_table_privilege('wecan.pending_registrations', 'UPDATE')
       OR has_table_privilege('wecan.pending_registrations', 'INSERT')
       OR has_table_privilege('wecan.user_security_events', 'INSERT')
       OR has_table_privilege('wecan.user_security_events', 'UPDATE') THEN
        RAISE EXCEPTION 'Cleanup role has excessive privileges';
    END IF;
END $$;
ROLLBACK;

-- Registration and account creation may add events, never read, rewrite or remove them.
BEGIN;
DO $$
BEGIN
    IF has_table_privilege('wecan_registration', 'wecan.user_security_events', 'SELECT')
       OR has_table_privilege('wecan_registration', 'wecan.user_security_events', 'DELETE')
       OR has_column_privilege('wecan_registration', 'wecan.user_security_events', 'user_id', 'INSERT')
       OR has_column_privilege('wecan_registration', 'wecan.user_security_events', 'session_id', 'INSERT')
       OR has_table_privilege('wecan_accounts', 'wecan.user_security_events', 'SELECT')
       OR has_table_privilege('wecan_accounts', 'wecan.user_security_events', 'DELETE')
       OR has_column_privilege('wecan_accounts', 'wecan.user_security_events', 'session_id', 'INSERT') THEN
        RAISE EXCEPTION 'An API role can read or rewrite security events';
    END IF;
    BEGIN
        INSERT INTO wecan.user_security_events (id, event_type, created_at)
        VALUES (gen_random_uuid(), 'Signed up with person@example.com', now());
        RAISE EXCEPTION 'Free-text event type accepted';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
END $$;
ROLLBACK;

-- Token server roles: the serving role cannot change clients or scopes and cannot reach accounts or sign-up data;
-- the client registration role can only write clients and scopes, and neither can delete a client.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF has_table_privilege('wecan_tokens', 'wecan.openiddict_applications', 'INSERT')
       OR has_table_privilege('wecan_tokens', 'wecan.openiddict_applications', 'UPDATE')
       OR has_table_privilege('wecan_tokens', 'wecan.openiddict_applications', 'DELETE')
       OR has_table_privilege('wecan_tokens', 'wecan.openiddict_scopes', 'INSERT')
       OR has_table_privilege('wecan_tokens', 'wecan.openiddict_scopes', 'UPDATE')
       OR NOT has_table_privilege('wecan_tokens', 'wecan.openiddict_tokens', 'INSERT')
       OR NOT has_table_privilege('wecan_tokens', 'wecan.openiddict_authorizations', 'UPDATE') THEN
        RAISE EXCEPTION 'wecan_tokens has the wrong privileges on the token tables';
    END IF;
    IF has_table_privilege('wecan_token_clients', 'wecan.openiddict_applications', 'DELETE')
       OR has_table_privilege('wecan_token_clients', 'wecan.openiddict_tokens', 'SELECT')
       OR has_table_privilege('wecan_token_clients', 'wecan.openiddict_authorizations', 'SELECT') THEN
        RAISE EXCEPTION 'wecan_token_clients can reach more than clients and scopes';
    END IF;
    -- Neither role may touch any table outside the token server's own four.
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v') AND c.relname NOT LIKE 'openiddict\_%'
      AND (has_table_privilege('wecan_tokens', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_table_privilege('wecan_token_clients', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_tokens', c.oid, 'SELECT, INSERT, UPDATE')
           OR has_any_column_privilege('wecan_token_clients', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'A token role can reach %', other;
    END IF;
    BEGIN
        INSERT INTO wecan.openiddict_applications (id, client_id, client_type, client_secret)
        VALUES (gen_random_uuid(), 'confidential-client', 'confidential', 'secret');
        RAISE EXCEPTION 'A confidential client with a secret was accepted';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
END $$;
ROLLBACK;

-- Sign-in role: reads only what a password check needs, changes no account and reaches nothing else.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    -- Since phone sign-in (step 3C) the verified number is a sign-in name like the email lookup key.
    IF NOT has_column_privilege('wecan_signin', 'wecan.users', 'password_hash', 'SELECT')
       OR NOT has_column_privilege('wecan_signin', 'wecan.users', 'phone_number', 'SELECT')
       OR NOT has_column_privilege('wecan_signin', 'wecan.users', 'phone_number_confirmed', 'SELECT')
       OR has_column_privilege('wecan_signin', 'wecan.users', 'email', 'SELECT')
       OR has_column_privilege('wecan_signin', 'wecan.users', 'username', 'SELECT')
       OR NOT has_column_privilege('wecan_signin', 'wecan.users', 'security_stamp', 'SELECT')
       OR has_any_column_privilege('wecan_signin', 'wecan.users', 'INSERT, UPDATE')
       OR has_table_privilege('wecan_signin', 'wecan.users', 'DELETE') THEN
        RAISE EXCEPTION 'wecan_signin has the wrong privileges on accounts';
    END IF;
    IF NOT has_column_privilege('wecan_signin', 'wecan.user_security_events', 'user_id', 'INSERT')
       OR has_column_privilege('wecan_signin', 'wecan.user_security_events', 'session_id', 'INSERT')
       OR has_any_column_privilege('wecan_signin', 'wecan.user_security_events', 'SELECT, UPDATE')
       OR has_table_privilege('wecan_signin', 'wecan.user_security_events', 'DELETE') THEN
        RAISE EXCEPTION 'wecan_signin has the wrong privileges on security events';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v')
      AND c.relname NOT IN ('users', 'user_security_events')
      AND (has_table_privilege('wecan_signin', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_signin', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_signin can reach %', other;
    END IF;
END $$;
ROLLBACK;

-- Sessions role: manages sessions and device choices, reads only statuses elsewhere, and never sees token material.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF has_any_column_privilege('wecan_sessions', 'wecan.users', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_sessions', 'wecan.users', 'password_hash', 'SELECT')
       OR has_column_privilege('wecan_sessions', 'wecan.users', 'email', 'SELECT')
       OR has_table_privilege('wecan_sessions', 'wecan.user_sessions', 'DELETE')
       OR has_column_privilege('wecan_sessions', 'wecan.user_sessions', 'user_id', 'UPDATE')
       OR has_column_privilege('wecan_sessions', 'wecan.user_sessions', 'expires_at', 'UPDATE')
       OR has_column_privilege('wecan_sessions', 'wecan.user_sessions', 'authorization_id', 'UPDATE')
       OR has_column_privilege('wecan_sessions', 'wecan.openiddict_authorizations', 'subject', 'SELECT')
       OR has_any_column_privilege('wecan_sessions', 'wecan.openiddict_authorizations', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_sessions', 'wecan.openiddict_tokens', 'SELECT, INSERT, UPDATE')
       OR has_any_column_privilege('wecan_sessions', 'wecan.user_security_events', 'SELECT, UPDATE')
       OR has_column_privilege('wecan_sessions', 'wecan.session_selections', 'user_id', 'UPDATE')
       OR has_column_privilege('wecan_sessions', 'wecan.user_sessions', 'created_at', 'UPDATE')
       OR NOT has_column_privilege('wecan_sessions', 'wecan.user_sessions', 'confirmed_at', 'UPDATE')
       OR has_column_privilege('wecan_sessions', 'wecan.session_confirmations', 'session_id', 'UPDATE')
       OR has_column_privilege('wecan_sessions', 'wecan.session_confirmations', 'expires_at', 'UPDATE')
       OR has_table_privilege('wecan_sessions', 'wecan.session_confirmations', 'DELETE') THEN
        RAISE EXCEPTION 'wecan_sessions has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v')
      AND c.relname NOT IN ('users', 'user_sessions', 'session_selections', 'session_confirmations',
                            'openiddict_authorizations', 'user_security_events')
      AND (has_table_privilege('wecan_sessions', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_sessions', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_sessions can reach %', other;
    END IF;
    BEGIN
        INSERT INTO wecan.session_selections (id, user_id, token_hash, created_at, expires_at)
        SELECT gen_random_uuid(), id, sha256('x'), now(), now() + interval '1 hour' FROM wecan.users LIMIT 1;
        RAISE EXCEPTION 'A long-lived session selection was accepted';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
    BEGIN
        INSERT INTO wecan.session_confirmations (id, session_id, confirmation_verifier, created_at, expires_at)
        VALUES (gen_random_uuid(), gen_random_uuid(), sha256('x'), now(), now() + interval '1 hour');
        RAISE EXCEPTION 'A long-lived session confirmation was accepted';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
END $$;
ROLLBACK;

-- Password reset role: changes only the password columns of an account, ends its codes, reset tokens and
-- sessions, and reads no profile, password hash, token material or other account data.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF NOT has_column_privilege('wecan_password_reset', 'wecan.users', 'password_hash', 'UPDATE')
       OR NOT has_function_privilege('wecan_password_reset', 'wecan.user_has_password(uuid)', 'EXECUTE')
       OR NOT has_column_privilege('wecan_password_reset', 'wecan.user_sessions', 'created_at', 'SELECT')
       OR has_column_privilege('wecan_password_reset', 'wecan.user_sessions', 'created_at', 'UPDATE')
       OR NOT has_column_privilege('wecan_password_reset', 'wecan.user_sessions', 'confirmed_at', 'SELECT')
       OR has_column_privilege('wecan_password_reset', 'wecan.user_sessions', 'confirmed_at', 'UPDATE')
       OR has_column_privilege('wecan_password_reset', 'wecan.users', 'password_hash', 'SELECT')
       OR has_column_privilege('wecan_password_reset', 'wecan.users', 'security_stamp', 'SELECT')
       OR has_column_privilege('wecan_password_reset', 'wecan.users', 'username', 'SELECT')
       OR has_column_privilege('wecan_password_reset', 'wecan.users', 'status', 'UPDATE')
       OR has_column_privilege('wecan_password_reset', 'wecan.users', 'email', 'UPDATE')
       OR has_column_privilege('wecan_password_reset', 'wecan.users', 'phone_number', 'UPDATE')
       OR has_any_column_privilege('wecan_password_reset', 'wecan.users', 'INSERT')
       OR has_table_privilege('wecan_password_reset', 'wecan.users', 'DELETE')
       OR has_column_privilege('wecan_password_reset', 'wecan.verification_challenges', 'pending_registration_id',
                               'SELECT')
       OR has_column_privilege('wecan_password_reset', 'wecan.verification_challenges', 'pending_registration_id',
                               'INSERT')
       OR has_column_privilege('wecan_password_reset', 'wecan.verification_challenges', 'code_verifier', 'UPDATE')
       OR has_table_privilege('wecan_password_reset', 'wecan.verification_challenges', 'DELETE')
       OR has_table_privilege('wecan_password_reset', 'wecan.verification_sends', 'DELETE')
       OR has_any_column_privilege('wecan_password_reset', 'wecan.verification_sends', 'UPDATE')
       OR has_column_privilege('wecan_password_reset', 'wecan.password_reset_tokens', 'token_verifier', 'UPDATE')
       OR has_column_privilege('wecan_password_reset', 'wecan.password_reset_tokens', 'expires_at', 'UPDATE')
       OR has_table_privilege('wecan_password_reset', 'wecan.password_reset_tokens', 'DELETE')
       OR has_column_privilege('wecan_password_reset', 'wecan.user_sessions', 'device_label', 'SELECT')
       OR has_any_column_privilege('wecan_password_reset', 'wecan.user_sessions', 'INSERT')
       OR has_column_privilege('wecan_password_reset', 'wecan.user_sessions', 'expires_at', 'UPDATE')
       OR has_table_privilege('wecan_password_reset', 'wecan.user_sessions', 'DELETE')
       OR has_any_column_privilege('wecan_password_reset', 'wecan.user_security_events', 'SELECT, UPDATE')
       OR has_column_privilege('wecan_password_reset', 'wecan.user_security_events', 'session_id', 'INSERT')
       OR has_table_privilege('wecan_password_reset', 'wecan.user_security_events', 'DELETE') THEN
        RAISE EXCEPTION 'wecan_password_reset has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v')
      AND c.relname NOT IN ('users', 'verification_sends', 'verification_challenges', 'password_reset_tokens',
                            'user_sessions', 'user_security_events')
      AND (has_table_privilege('wecan_password_reset', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_password_reset', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_password_reset can reach %', other;
    END IF;
END $$;
ROLLBACK;

-- External sign-in role: reads account links and verified addresses, starts provider sign-up drafts, hands them to
-- the app and issues their registration tokens. It cannot create accounts or links, read secrets or profiles, or
-- remove a live draft.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF NOT has_column_privilege('wecan_external_signin', 'wecan.user_logins', 'user_id', 'SELECT')
       OR has_any_column_privilege('wecan_external_signin', 'wecan.user_logins', 'INSERT, UPDATE')
       OR has_table_privilege('wecan_external_signin', 'wecan.user_logins', 'DELETE')
       OR NOT has_column_privilege('wecan_external_signin', 'wecan.users', 'normalized_email', 'SELECT')
       OR has_column_privilege('wecan_external_signin', 'wecan.users', 'email', 'SELECT')
       OR has_column_privilege('wecan_external_signin', 'wecan.users', 'password_hash', 'SELECT')
       OR has_column_privilege('wecan_external_signin', 'wecan.users', 'security_stamp', 'SELECT')
       OR has_column_privilege('wecan_external_signin', 'wecan.users', 'phone_number', 'SELECT')
       OR has_any_column_privilege('wecan_external_signin', 'wecan.users', 'INSERT, UPDATE')
       OR has_table_privilege('wecan_external_signin', 'wecan.users', 'DELETE')
       OR NOT has_column_privilege('wecan_external_signin', 'wecan.pending_registrations', 'provider_key', 'INSERT')
       OR has_column_privilege('wecan_external_signin', 'wecan.pending_registrations', 'destination', 'INSERT')
       OR has_column_privilege('wecan_external_signin', 'wecan.pending_registrations', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_external_signin', 'wecan.pending_registrations', 'username', 'SELECT')
       OR has_column_privilege('wecan_external_signin', 'wecan.pending_registrations', 'provider_key', 'UPDATE')
       OR has_column_privilege('wecan_external_signin', 'wecan.pending_registrations', 'expires_at', 'UPDATE')
       OR has_column_privilege('wecan_external_signin', 'wecan.pending_registrations', 'verified_at', 'UPDATE')
       OR has_table_privilege('wecan_external_signin', 'wecan.pending_registrations', 'DELETE')
       OR NOT has_function_privilege('wecan_external_signin',
                                     'wecan.remove_expired_provider_draft(text, text, timestamptz)', 'EXECUTE')
       OR has_function_privilege('public', 'wecan.remove_expired_provider_draft(text, text, timestamptz)', 'EXECUTE')
       OR has_column_privilege('wecan_external_signin', 'wecan.registration_tokens', 'token_verifier', 'SELECT')
       OR has_column_privilege('wecan_external_signin', 'wecan.registration_tokens', 'expires_at', 'UPDATE')
       OR has_table_privilege('wecan_external_signin', 'wecan.registration_tokens', 'DELETE')
       OR has_column_privilege('wecan_external_signin', 'wecan.external_sign_in_tickets', 'ticket_verifier', 'UPDATE')
       OR has_column_privilege('wecan_external_signin', 'wecan.external_sign_in_tickets', 'expires_at', 'UPDATE')
       OR has_table_privilege('wecan_external_signin', 'wecan.external_sign_in_tickets', 'DELETE')
       OR has_column_privilege('wecan_external_signin', 'wecan.registration_handoffs', 'code_challenge', 'UPDATE')
       OR has_column_privilege('wecan_external_signin', 'wecan.registration_handoffs', 'expires_at', 'UPDATE')
       OR has_table_privilege('wecan_external_signin', 'wecan.registration_handoffs', 'DELETE')
       OR NOT has_column_privilege('wecan_external_signin', 'wecan.provider_link_offers', 'offer_verifier', 'INSERT')
       OR has_any_column_privilege('wecan_external_signin', 'wecan.provider_link_offers', 'SELECT, UPDATE')
       OR has_table_privilege('wecan_external_signin', 'wecan.provider_link_offers', 'DELETE')
       OR has_function_privilege('wecan_external_signin', 'wecan.user_has_password(uuid)', 'EXECUTE')
       OR NOT has_column_privilege('wecan_external_signin', 'wecan.apple_refresh_tokens', 'token_ciphertext', 'INSERT')
       OR has_column_privilege('wecan_external_signin', 'wecan.apple_refresh_tokens', 'token_ciphertext', 'SELECT')
       OR has_table_privilege('wecan_external_signin', 'wecan.apple_refresh_tokens', 'DELETE')
       OR has_any_column_privilege('wecan_external_signin', 'wecan.user_security_events', 'SELECT, UPDATE')
       OR has_column_privilege('wecan_external_signin', 'wecan.user_security_events', 'session_id', 'INSERT')
       OR has_table_privilege('wecan_external_signin', 'wecan.user_security_events', 'DELETE') THEN
        RAISE EXCEPTION 'wecan_external_signin has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v')
      AND c.relname NOT IN ('users', 'user_logins', 'pending_registrations', 'registration_tokens',
                            'external_sign_in_tickets', 'registration_handoffs', 'provider_link_offers',
                            'apple_refresh_tokens', 'user_security_events')
      AND (has_table_privilege('wecan_external_signin', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_external_signin', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_external_signin can reach %', other;
    END IF;
END $$;
ROLLBACK;

-- Only the account creation role links identities, and only the external sign-in and cleanup roles reach tickets
-- and handoff codes.
BEGIN;
DO $$
DECLARE
    reach text;
BEGIN
    IF NOT has_column_privilege('wecan_accounts', 'wecan.user_logins', 'provider_key', 'INSERT')
       OR has_table_privilege('wecan_accounts', 'wecan.user_logins', 'DELETE')
       OR has_any_column_privilege('wecan_accounts', 'wecan.user_logins', 'UPDATE') THEN
        RAISE EXCEPTION 'wecan_accounts has the wrong user_logins privileges';
    END IF;
    SELECT string_agg(r.rolname || ' on ' || t.name, ', ') INTO reach
    FROM pg_roles r CROSS JOIN (VALUES ('wecan.external_sign_in_tickets'), ('wecan.registration_handoffs')) t(name)
    WHERE r.rolname LIKE 'wecan\_%' AND r.rolname NOT IN ('wecan_external_signin', 'wecan_cleanup', 'wecan_owner',
                                                          'wecan_writer', 'wecan_reader', 'wecan_migrator')
      AND (has_table_privilege(r.oid, t.name, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, t.name, 'SELECT, INSERT, UPDATE'));
    IF reach IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to provider sign-in records: %', reach;
    END IF;
END $$;
ROLLBACK;

-- Provider links role: ends link offers, adds, lists and removes an account's provider links, and reads only the
-- status and address of accounts and the sign-in time of sessions. It cannot read passwords, create offers or
-- accounts, change accounts or sessions, or read events.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF NOT has_column_privilege('wecan_provider_links', 'wecan.provider_link_offers', 'used_at', 'UPDATE')
       OR has_column_privilege('wecan_provider_links', 'wecan.provider_link_offers', 'offer_verifier', 'UPDATE')
       OR has_column_privilege('wecan_provider_links', 'wecan.provider_link_offers', 'expires_at', 'UPDATE')
       OR has_any_column_privilege('wecan_provider_links', 'wecan.provider_link_offers', 'INSERT')
       OR has_table_privilege('wecan_provider_links', 'wecan.provider_link_offers', 'DELETE')
       OR NOT has_column_privilege('wecan_provider_links', 'wecan.user_logins', 'provider_key', 'INSERT')
       OR NOT has_table_privilege('wecan_provider_links', 'wecan.user_logins', 'DELETE')
       OR has_any_column_privilege('wecan_provider_links', 'wecan.user_logins', 'UPDATE')
       OR NOT has_column_privilege('wecan_provider_links', 'wecan.users', 'normalized_email', 'SELECT')
       OR has_column_privilege('wecan_provider_links', 'wecan.users', 'password_hash', 'SELECT')
       OR has_column_privilege('wecan_provider_links', 'wecan.users', 'security_stamp', 'SELECT')
       OR has_column_privilege('wecan_provider_links', 'wecan.users', 'phone_number', 'SELECT')
       OR has_column_privilege('wecan_provider_links', 'wecan.users', 'username', 'SELECT')
       OR has_any_column_privilege('wecan_provider_links', 'wecan.users', 'INSERT, UPDATE')
       OR has_table_privilege('wecan_provider_links', 'wecan.users', 'DELETE')
       OR NOT has_column_privilege('wecan_provider_links', 'wecan.user_sessions', 'created_at', 'SELECT')
       OR NOT has_column_privilege('wecan_provider_links', 'wecan.user_sessions', 'confirmed_at', 'SELECT')
       OR has_column_privilege('wecan_provider_links', 'wecan.user_sessions', 'device_key', 'SELECT')
       OR has_any_column_privilege('wecan_provider_links', 'wecan.user_sessions', 'INSERT, UPDATE')
       OR has_table_privilege('wecan_provider_links', 'wecan.user_sessions', 'DELETE')
       OR NOT has_function_privilege('wecan_provider_links', 'wecan.user_has_password(uuid)', 'EXECUTE')
       OR has_function_privilege('public', 'wecan.user_has_password(uuid)', 'EXECUTE')
       OR has_any_column_privilege('wecan_provider_links', 'wecan.user_security_events', 'SELECT, UPDATE')
       OR has_column_privilege('wecan_provider_links', 'wecan.user_security_events', 'session_id', 'INSERT')
       OR has_table_privilege('wecan_provider_links', 'wecan.user_security_events', 'DELETE') THEN
        RAISE EXCEPTION 'wecan_provider_links has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v')
      AND c.relname NOT IN ('users', 'user_logins', 'user_sessions', 'provider_link_offers', 'user_security_events')
      AND (has_table_privilege('wecan_provider_links', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_provider_links', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_provider_links can reach %', other;
    END IF;
END $$;
ROLLBACK;

-- Only the account creation role (at sign-up) and the provider links role (after a password) add links, only the
-- provider links role removes them, and only the external sign-in, provider links and cleanup roles reach link
-- offers.
BEGIN;
DO $$
DECLARE
    reach text;
BEGIN
    SELECT string_agg(r.rolname, ', ') INTO reach
    FROM pg_roles r
    WHERE r.rolname LIKE 'wecan\_%' AND r.rolname NOT IN ('wecan_accounts', 'wecan_provider_links', 'wecan_owner',
                                                          'wecan_writer', 'wecan_migrator', 'wecan_account_deletion')
      AND (has_any_column_privilege(r.oid, 'wecan.user_logins', 'INSERT, UPDATE')
           OR has_table_privilege(r.oid, 'wecan.user_logins', 'DELETE'));
    IF reach IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected write access to provider links: %', reach;
    END IF;
    SELECT string_agg(r.rolname, ', ') INTO reach
    FROM pg_roles r
    WHERE r.rolname LIKE 'wecan\_%' AND r.rolname NOT IN ('wecan_external_signin', 'wecan_provider_links',
                                                          'wecan_cleanup', 'wecan_owner', 'wecan_writer',
                                                          'wecan_reader', 'wecan_migrator')
      AND (has_table_privilege(r.oid, 'wecan.provider_link_offers', 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, 'wecan.provider_link_offers', 'SELECT, INSERT, UPDATE'));
    IF reach IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to link offers: %', reach;
    END IF;
END $$;
ROLLBACK;

-- Account deletion role (step 5A): schedules, cancels and completes deletions. It reads only the status, address,
-- username, stamp and deletion dates of accounts, never a password hash, profile or consent, never adds links,
-- accounts or sessions, and never reads events.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF NOT has_column_privilege('wecan_account_deletion', 'wecan.users', 'deletion_due_at', 'UPDATE')
       OR NOT has_column_privilege('wecan_account_deletion', 'wecan.users', 'deactivated_at', 'UPDATE')
       OR NOT has_column_privilege('wecan_account_deletion', 'wecan.reactivation_choices', 'used_at', 'UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.reactivation_choices', 'token_hash', 'UPDATE')
       OR NOT has_column_privilege('wecan_account_deletion', 'wecan.users', 'password_hash', 'UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.users', 'password_hash', 'SELECT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.users', 'phone_number', 'SELECT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.users', 'id', 'UPDATE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.users', 'INSERT')
       OR has_table_privilege('wecan_account_deletion', 'wecan.users', 'DELETE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.user_profiles', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.user_profiles', 'date_of_birth', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.user_profiles', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.discovery_profiles', 'bio', 'SELECT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.discovery_profiles', 'area_code', 'SELECT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.discovery_profiles', 'bio', 'UPDATE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.discovery_profiles', 'INSERT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.blocks', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.saved_items', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.account_notices', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.account_notices', 'rule', 'SELECT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.saved_items', 'item_id', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.connections', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.connections', 'introduction', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.people_choices', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.people_choices', 'wants_contact', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.notifications', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.messages', 'text', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.messages', 'INSERT')
       OR has_table_privilege('wecan_account_deletion', 'wecan.messages', 'DELETE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.conversation_members', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.conversations', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.media_files', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.now_sessions', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.now_sessions', 'note', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.now_invitations', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.now_invitations', 'note', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.activities', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.activities', 'title', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.activity_members', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.events', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.events', 'title', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.event_registrations', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.communities', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.communities', 'name', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.community_members', 'INSERT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.community_members', 'role', 'UPDATE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.content_checks', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.content_checks', 'content', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.community_posts', 'INSERT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.community_posts', 'text', 'SELECT')
       OR has_table_privilege('wecan_account_deletion', 'wecan.community_posts', 'DELETE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.community_replies', 'INSERT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.community_replies', 'text', 'SELECT')
       OR has_table_privilege('wecan_account_deletion', 'wecan.community_replies', 'DELETE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.media_files', 'storage_key', 'SELECT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.appeals', 'text', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.appeals', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.sign_up_reviews', 'explanation', 'SELECT')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.sign_up_reviews', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.users', 'phone_number', 'SELECT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.account_page_visits', 'expires_at', 'UPDATE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.user_logins', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.user_sessions', 'INSERT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.user_sessions', 'expires_at', 'UPDATE')
       OR NOT has_column_privilege('wecan_account_deletion', 'wecan.user_sessions', 'confirmed_at', 'SELECT')
       OR has_column_privilege('wecan_account_deletion', 'wecan.user_sessions', 'confirmed_at', 'UPDATE')
       OR has_table_privilege('wecan_account_deletion', 'wecan.user_sessions', 'DELETE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.username_holds', 'username', 'UPDATE')
       OR has_table_privilege('wecan_account_deletion', 'wecan.username_holds', 'DELETE')
       OR NOT has_function_privilege('wecan_account_deletion', 'wecan.user_has_password(uuid)', 'EXECUTE')
       OR has_any_column_privilege('wecan_account_deletion', 'wecan.user_security_events', 'SELECT, UPDATE')
       OR has_column_privilege('wecan_account_deletion', 'wecan.user_security_events', 'session_id', 'INSERT')
       OR has_table_privilege('wecan_account_deletion', 'wecan.user_security_events', 'DELETE') THEN
        RAISE EXCEPTION 'wecan_account_deletion has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v')
      AND c.relname NOT IN ('users', 'user_sessions', 'deletion_cancellations', 'password_reset_tokens',
                            'session_selections', 'verification_challenges', 'user_profiles', 'user_claims',
                            'user_tokens', 'user_logins', 'apple_refresh_tokens', 'username_holds',
                            'reactivation_choices', 'user_security_events', 'discovery_profiles', 'blocks',
                            'saved_items', 'connections', 'people_choices', 'outbox_events', 'notifications', 'messages',
                            'conversation_members', 'conversations', 'account_notices', 'name_requirements',
                            'now_sessions', 'now_invitations', 'activities', 'activity_members',
                            'communities', 'community_members', 'content_checks', 'community_posts',
                            'community_replies', 'events', 'event_registrations', 'opportunities',
                            'opportunity_applications', 'push_devices', 'notification_settings',
                            'account_page_visits', 'appeals', 'sign_up_reviews')
      AND (has_table_privilege('wecan_account_deletion', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_account_deletion', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_account_deletion can reach %', other;
    END IF;
END $$;
ROLLBACK;

-- Account names role (step 5C): changes the display name and username of an account and holds the name given up. It
-- never reads a password hash, contact, full name or birth date, never removes a hold, and reaches nothing else.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF NOT has_column_privilege('wecan_account_names', 'wecan.users', 'username', 'UPDATE')
       OR NOT has_column_privilege('wecan_account_names', 'wecan.users', 'username_changed_at', 'UPDATE')
       OR NOT has_column_privilege('wecan_account_names', 'wecan.user_profiles', 'display_name', 'UPDATE')
       OR NOT has_column_privilege('wecan_account_names', 'wecan.username_holds', 'release_at', 'UPDATE')
       OR has_column_privilege('wecan_account_names', 'wecan.users', 'status', 'UPDATE')
       OR has_column_privilege('wecan_account_names', 'wecan.users', 'password_hash', 'SELECT')
       OR has_column_privilege('wecan_account_names', 'wecan.users', 'email', 'SELECT')
       OR has_column_privilege('wecan_account_names', 'wecan.users', 'phone_number', 'SELECT')
       OR has_column_privilege('wecan_account_names', 'wecan.users', 'security_stamp', 'SELECT')
       OR has_column_privilege('wecan_account_names', 'wecan.users', 'email', 'UPDATE')
       OR has_any_column_privilege('wecan_account_names', 'wecan.users', 'INSERT')
       OR has_table_privilege('wecan_account_names', 'wecan.users', 'DELETE')
       OR has_column_privilege('wecan_account_names', 'wecan.user_profiles', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_account_names', 'wecan.user_profiles', 'full_name', 'UPDATE')
       OR has_column_privilege('wecan_account_names', 'wecan.user_profiles', 'date_of_birth', 'SELECT')
       OR has_any_column_privilege('wecan_account_names', 'wecan.user_profiles', 'INSERT')
       OR has_table_privilege('wecan_account_names', 'wecan.user_profiles', 'DELETE')
       OR has_column_privilege('wecan_account_names', 'wecan.username_holds', 'username', 'UPDATE')
       OR has_table_privilege('wecan_account_names', 'wecan.username_holds', 'DELETE')
       OR has_any_column_privilege('wecan_account_names', 'wecan.user_security_events', 'SELECT, UPDATE')
       OR has_any_column_privilege('wecan_account_names', 'wecan.name_requirements', 'INSERT')
       OR has_column_privilege('wecan_account_names', 'wecan.name_requirements', 'refused_name', 'UPDATE')
       OR has_table_privilege('wecan_account_names', 'wecan.name_requirements', 'DELETE')
       OR has_column_privilege('wecan_account_names', 'wecan.user_security_events', 'session_id', 'INSERT')
       OR has_table_privilege('wecan_account_names', 'wecan.user_security_events', 'DELETE') THEN
        RAISE EXCEPTION 'wecan_account_names has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v')
      AND c.relname NOT IN ('users', 'user_profiles', 'username_holds', 'user_security_events', 'name_requirements')
      AND (has_table_privilege('wecan_account_names', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_account_names', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_account_names can reach %', other;
    END IF;
END $$;
ROLLBACK;

-- Discovery profile role (step D1): reads and saves one person's answers, records the consent to appear and reads the
-- choice lists. It reaches no account, birth date or consent history, no centre of an area, and changes no list.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF NOT has_column_privilege('wecan_discovery_profile', 'wecan.discovery_profiles', 'visible_since', 'UPDATE')
       OR NOT has_table_privilege('wecan_discovery_profile', 'wecan.user_interests', 'DELETE')
       OR NOT has_table_privilege('wecan_discovery_profile', 'wecan.area_choices', 'SELECT')
       OR NOT has_column_privilege('wecan_discovery_profile', 'wecan.user_consents', 'action', 'INSERT')
       OR NOT has_function_privilege('wecan_discovery_profile', 'wecan.discovery_age(uuid)', 'EXECUTE')
       OR has_column_privilege('wecan_discovery_profile', 'wecan.discovery_profiles', 'visible_since', 'INSERT')
       OR has_table_privilege('wecan_discovery_profile', 'wecan.discovery_profiles', 'DELETE')
       OR has_column_privilege('wecan_discovery_profile', 'wecan.discovery_profiles', 'user_id', 'UPDATE')
       OR has_any_column_privilege('wecan_discovery_profile', 'wecan.user_consents', 'SELECT, UPDATE')
       OR has_table_privilege('wecan_discovery_profile', 'wecan.user_consents', 'DELETE')
       OR has_any_column_privilege('wecan_discovery_profile', 'wecan.consent_documents', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_discovery_profile', 'wecan.interests', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_discovery_profile', 'wecan.languages', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_discovery_profile', 'wecan.activity_categories', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_discovery_profile', 'wecan.area_choices', 'INSERT, UPDATE') THEN
        RAISE EXCEPTION 'wecan_discovery_profile has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v')
      AND c.relname NOT IN ('discovery_profiles', 'user_intents', 'user_interests', 'user_languages', 'interests',
                            'languages', 'area_choices', 'activity_categories', 'consent_documents', 'user_consents')
      AND (has_table_privilege('wecan_discovery_profile', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_discovery_profile', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_discovery_profile can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || f.proname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.proname IN ('can_use_discovery', 'lock_discovery_account', 'fold_area_name',
                                                 'discovery_age')
      AND r.rolname LIKE 'wecan\_%' AND (r.rolname NOT IN ('wecan_owner', 'wecan_discovery_profile', 'wecan_safety', 'wecan_discovery',
                                                            'wecan_connections', 'wecan_notifications', 'wecan_chat',
                                                            'wecan_photos', 'wecan_people', 'wecan_now',
                                                            'wecan_activities', 'wecan_communities', 'wecan_events',
                                                            'wecan_places', 'wecan_opportunities', 'wecan_band')
           OR (r.rolname <> 'wecan_owner' AND r.rolname <> 'wecan_discovery_profile'
               AND f.proname IN ('fold_area_name', 'discovery_age'))
           OR (r.rolname IN ('wecan_notifications', 'wecan_people', 'wecan_places')
               AND f.proname = 'lock_discovery_account'))
      AND has_function_privilege(r.oid, f.oid, 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected Discovery function access: %', other;
    END IF;
END $$;
ROLLBACK;

-- Safety role (step D2): changes blocks, adds reports without being able to read them, and reads the banned words. It
-- reaches no contact, birth date or profile, and no other role reads a block, a report or the two visibility rules.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF NOT has_table_privilege('wecan_safety', 'wecan.blocks', 'DELETE')
       OR NOT has_column_privilege('wecan_safety', 'wecan.reports', 'content_copy', 'INSERT')
       OR has_any_column_privilege('wecan_safety', 'wecan.blocks', 'UPDATE')
       OR has_column_privilege('wecan_safety', 'wecan.reports', 'content_copy', 'SELECT')
       OR has_column_privilege('wecan_safety', 'wecan.reports', 'note', 'SELECT')
       OR has_column_privilege('wecan_safety', 'wecan.reports', 'subject_id', 'SELECT')
       OR has_column_privilege('wecan_safety', 'wecan.reports', 'status', 'INSERT')
       OR has_any_column_privilege('wecan_safety', 'wecan.reports', 'UPDATE')
       OR has_table_privilege('wecan_safety', 'wecan.reports', 'DELETE')
       OR has_any_column_privilege('wecan_safety', 'wecan.banned_words', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_safety', 'wecan.users', 'email', 'SELECT')
       OR has_column_privilege('wecan_safety', 'wecan.users', 'phone_number', 'SELECT')
       OR has_any_column_privilege('wecan_safety', 'wecan.users', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_safety', 'wecan.user_profiles', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_safety', 'wecan.user_profiles', 'date_of_birth', 'SELECT')
       OR has_any_column_privilege('wecan_safety', 'wecan.user_profiles', 'INSERT, UPDATE') THEN
        RAISE EXCEPTION 'wecan_safety has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v')
      AND c.relname NOT IN ('blocks', 'reports', 'banned_words', 'users', 'user_profiles')
      AND (has_table_privilege('wecan_safety', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_safety', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_safety can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relname IN ('blocks', 'reports', 'banned_words', 'name_requirements')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname NOT IN ('wecan_owner', 'wecan_safety', 'wecan_writer', 'wecan_migrator')
      AND NOT (r.rolname = 'wecan_account_deletion' AND c.relname IN ('blocks', 'name_requirements'))
      AND NOT (r.rolname = 'wecan_account_names' AND c.relname = 'name_requirements')
      AND NOT (r.rolname = 'wecan_registration' AND c.relname = 'banned_words')
      AND NOT (r.rolname = 'wecan_moderation' AND c.relname IN ('reports', 'banned_words'))
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to Safety tables: %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || f.proname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.proname IN ('lock_pair', 'may_interact', 'can_discover', 'profile_report_copy',
                                                  'report_target', 'end_contact', 'end_contact_on_block',
                                                  'keep_names_at_block', 'names_before_block', 'require_new_name',
                                                  'plan_start', 'person_by_username')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname <> 'wecan_owner'
      AND NOT (r.rolname = 'wecan_safety' AND f.proname IN ('lock_pair', 'report_target'))
      AND NOT (r.rolname = 'wecan_chat' AND f.proname = 'names_before_block')
      AND NOT (r.rolname = 'wecan_moderation' AND f.proname = 'require_new_name')
      AND NOT (r.rolname IN ('wecan_connections', 'wecan_now', 'wecan_activities', 'wecan_communities', 'wecan_events')
               AND f.proname IN ('lock_pair', 'may_interact', 'can_discover'))
      AND NOT (r.rolname = 'wecan_opportunities' AND f.proname IN ('lock_pair', 'may_interact', 'can_discover'))
      AND NOT (r.rolname = 'wecan_notifications' AND f.proname IN ('may_interact', 'can_discover', 'plan_start'))
      AND NOT (r.rolname = 'wecan_people' AND f.proname IN ('can_discover', 'person_by_username'))
      AND has_function_privilege(r.oid, f.oid, 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected Safety function access: %', other;
    END IF;
END $$;
ROLLBACK;

-- Shared Discovery role (step D5): reads the feature switches without changing them, and keeps saved items. It reaches
-- nothing else, and no other role reads what a person saved. Every feature ships switched off.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF NOT has_column_privilege('wecan_discovery', 'wecan.feature_switches', 'is_on', 'SELECT')
       OR NOT has_table_privilege('wecan_discovery', 'wecan.saved_items', 'DELETE')
       OR has_any_column_privilege('wecan_discovery', 'wecan.feature_switches', 'INSERT, UPDATE')
       OR has_table_privilege('wecan_discovery', 'wecan.feature_switches', 'DELETE')
       OR has_any_column_privilege('wecan_discovery', 'wecan.saved_items', 'UPDATE') THEN
        RAISE EXCEPTION 'wecan_discovery has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v')
      AND c.relname NOT IN ('feature_switches', 'saved_items')
      AND (has_table_privilege('wecan_discovery', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_discovery', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_discovery can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relname IN ('feature_switches', 'saved_items')
      AND r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_discovery', 'wecan_writer', 'wecan_migrator')
      AND NOT (r.rolname = 'wecan_account_deletion' AND c.relname = 'saved_items')
      AND NOT (r.rolname = 'wecan_moderation' AND c.relname = 'feature_switches')
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to shared Discovery tables: %', other;
    END IF;
    IF (SELECT count(*) FROM wecan.feature_switches WHERE NOT is_on) <> 8 THEN
        RAISE EXCEPTION 'a Discovery feature is missing or ships switched on';
    END IF;
END $$;
ROLLBACK;

-- Connections and notifications roles (step D3). The first adds events and cannot read them. The second reads events and
-- cannot add them, and never sees a request. Neither reaches a contact, a birth date, a bio or a block.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF has_any_column_privilege('wecan_connections', 'wecan.outbox_events', 'SELECT, UPDATE')
       OR has_table_privilege('wecan_connections', 'wecan.outbox_events', 'DELETE')
       OR has_column_privilege('wecan_connections', 'wecan.connections', 'requester_id', 'UPDATE')
       OR has_any_column_privilege('wecan_connections', 'wecan.users', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_connections', 'wecan.users', 'email', 'SELECT')
       OR has_column_privilege('wecan_connections', 'wecan.users', 'phone_number', 'SELECT')
       OR has_column_privilege('wecan_connections', 'wecan.user_profiles', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_connections', 'wecan.user_profiles', 'date_of_birth', 'SELECT')
       OR has_any_column_privilege('wecan_connections', 'wecan.user_profiles', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_connections', 'wecan.discovery_profiles', 'bio', 'SELECT')
       OR has_any_column_privilege('wecan_connections', 'wecan.discovery_profiles', 'INSERT, UPDATE') THEN
        RAISE EXCEPTION 'wecan_connections has the wrong privileges';
    END IF;
    IF has_any_column_privilege('wecan_notifications', 'wecan.outbox_events', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_notifications', 'wecan.notifications', 'user_id', 'UPDATE')
       OR has_any_column_privilege('wecan_notifications', 'wecan.account_notices', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_notifications', 'wecan.push_devices', 'user_id', 'UPDATE')
       OR has_column_privilege('wecan_notifications', 'wecan.phone_alerts', 'notification_id', 'UPDATE')
       OR has_table_privilege('wecan_notifications', 'wecan.notification_settings', 'DELETE')
       OR has_column_privilege('wecan_notifications', 'wecan.user_profiles', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_notifications', 'wecan.user_profiles', 'date_of_birth', 'SELECT')
       OR has_any_column_privilege('wecan_notifications', 'wecan.user_profiles', 'INSERT, UPDATE') THEN
        RAISE EXCEPTION 'wecan_notifications has the wrong privileges';
    END IF;
    SELECT string_agg(r.role || ' ' || c.relname, ', ') INTO other
    FROM (VALUES ('wecan_connections', ARRAY['connections', 'outbox_events', 'users', 'user_profiles',
                                             'discovery_profiles', 'conversation_links', 'shown_photos',
                                             'people_choices']),
                 ('wecan_notifications', ARRAY['notifications', 'outbox_events', 'user_profiles',
                                               'account_notices', 'push_devices', 'phone_alerts',
                                               'notification_settings', 'shown_photos'])) r(role, tables)
    CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v') AND c.relname <> ALL (r.tables)
      AND (has_table_privilege(r.role, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.role, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'a role reaches more than it should: %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relname IN ('connections', 'notifications')
      AND r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator', 'wecan_account_deletion',
                            'wecan_' || c.relname)
      AND NOT (r.rolname IN ('wecan_people', 'wecan_now', 'wecan_activities', 'wecan_communities', 'wecan_events')
               AND c.relname = 'connections')
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to connections or notifications: %', other;
    END IF;
    -- What somebody chose about another person is read by one role only.
    SELECT string_agg(r.rolname, ', ') INTO other
    FROM pg_roles r
    WHERE r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator', 'wecan_connections')
      AND (has_column_privilege(r.oid, 'wecan.people_choices', 'wants_contact', 'SELECT')
           OR has_any_column_privilege(r.oid, 'wecan.people_choices', 'INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to choices about people: %', other;
    END IF;
END $$;
ROLLBACK;

-- Chat role (step D4): adds and reads messages and cannot change one, open a chat, add a member or let a chat stay open.
-- No other role reads a message, and only the features where two people agree open a chat.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF has_any_column_privilege('wecan_chat', 'wecan.messages', 'UPDATE')
       OR has_table_privilege('wecan_chat', 'wecan.messages', 'DELETE')
       OR has_any_column_privilege('wecan_chat', 'wecan.conversations', 'INSERT')
       OR has_column_privilege('wecan_chat', 'wecan.conversations', 'low_id', 'UPDATE')
       OR has_table_privilege('wecan_chat', 'wecan.conversations', 'DELETE')
       OR has_any_column_privilege('wecan_chat', 'wecan.conversation_members', 'INSERT')
       OR has_column_privilege('wecan_chat', 'wecan.conversation_members', 'user_id', 'UPDATE')
       OR has_table_privilege('wecan_chat', 'wecan.conversation_members', 'DELETE')
       OR has_any_column_privilege('wecan_chat', 'wecan.conversation_links', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_chat', 'wecan.outbox_events', 'SELECT, UPDATE')
       OR has_column_privilege('wecan_chat', 'wecan.users', 'email', 'SELECT')
       OR has_column_privilege('wecan_chat', 'wecan.users', 'phone_number', 'SELECT')
       OR has_any_column_privilege('wecan_chat', 'wecan.users', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_chat', 'wecan.activities', 'INSERT, UPDATE')
       OR has_table_privilege('wecan_chat', 'wecan.activities', 'DELETE')
       OR has_column_privilege('wecan_chat', 'wecan.activities', 'meeting_place', 'SELECT')
       OR has_column_privilege('wecan_chat', 'wecan.activities', 'host_id', 'SELECT')
       OR has_column_privilege('wecan_chat', 'wecan.user_profiles', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_chat', 'wecan.user_profiles', 'date_of_birth', 'SELECT')
       OR has_any_column_privilege('wecan_chat', 'wecan.user_profiles', 'INSERT, UPDATE') THEN
        RAISE EXCEPTION 'wecan_chat has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v')
      AND c.relname NOT IN ('conversations', 'conversation_links', 'conversation_members', 'messages', 'outbox_events',
                            'users', 'user_profiles', 'shown_photos', 'activities')
      AND (has_table_privilege('wecan_chat', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_chat', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_chat can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan'
      AND c.relname IN ('conversations', 'conversation_links', 'conversation_members', 'messages')
      AND r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator', 'wecan_chat')
      AND NOT (r.rolname = 'wecan_account_deletion' AND c.relname <> 'conversation_links')
      AND NOT (r.rolname IN ('wecan_connections', 'wecan_now', 'wecan_opportunities')
               AND c.relname = 'conversation_links')
      AND NOT (r.rolname = 'wecan_activities' AND c.relname = 'conversations')
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to chats: %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || f.proname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.proname IN ('open_private_chat', 'end_chat_link', 'chat_state', 'signal_live',
                                                  'delete_own_message', 'has_muted_chat', 'signal_typing')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname <> 'wecan_owner'
      AND NOT (r.rolname = 'wecan_connections' AND f.proname IN ('open_private_chat', 'end_chat_link'))
      AND NOT (r.rolname IN ('wecan_now', 'wecan_opportunities') AND f.proname = 'open_private_chat')
      AND NOT (r.rolname = 'wecan_chat' AND f.proname IN ('chat_state', 'signal_live', 'delete_own_message',
                                                                'signal_typing'))
      AND NOT (r.rolname = 'wecan_notifications' AND f.proname IN ('signal_live', 'has_muted_chat'))
      AND has_function_privilege(r.oid, f.oid, 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected chat function access: %', other;
    END IF;
END $$;
ROLLBACK;

-- The shipped lists: every local level of Nepal under one of 77 districts and 7 provinces, each with a centre inside
-- the country, and a visible profile that cannot lack an answer.
BEGIN;
DO $$
BEGIN
    IF (SELECT count(*) FROM wecan.areas WHERE kind = 1) <> 7
       OR (SELECT count(*) FROM wecan.areas WHERE kind = 2) <> 77
       OR (SELECT array_agg(total ORDER BY kind) FROM (SELECT kind, count(*) AS total FROM wecan.areas WHERE kind >= 3
                                                       GROUP BY kind) k) <> ARRAY[6, 11, 276, 460]::bigint[]
       OR (SELECT count(*) FROM wecan.area_choices) <> 753
       OR EXISTS (SELECT FROM wecan.areas WHERE kind >= 3 AND (latitude NOT BETWEEN 26.3 AND 30.5
                                                               OR longitude NOT BETWEEN 80 AND 88.3)) THEN
        RAISE EXCEPTION 'the areas of Nepal are incomplete';
    END IF;
END $$;
ROLLBACK;

-- Only the account deletion role reads stored Apple tokens; only the external sign-in role writes them.
BEGIN;
DO $$
DECLARE
    reach text;
BEGIN
    SELECT string_agg(r.rolname, ', ') INTO reach
    FROM pg_roles r
    WHERE r.rolname LIKE 'wecan\_%' AND r.rolname NOT IN ('wecan_account_deletion', 'wecan_owner', 'wecan_writer',
                                                          'wecan_migrator')
      AND has_column_privilege(r.oid, 'wecan.apple_refresh_tokens', 'token_ciphertext', 'SELECT');
    IF reach IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected read access to Apple tokens: %', reach;
    END IF;
    SELECT string_agg(r.rolname, ', ') INTO reach
    FROM pg_roles r
    WHERE r.rolname LIKE 'wecan\_%' AND r.rolname NOT IN ('wecan_external_signin', 'wecan_owner', 'wecan_writer',
                                                          'wecan_migrator')
      AND has_any_column_privilege(r.oid, 'wecan.apple_refresh_tokens', 'INSERT, UPDATE');
    IF reach IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected write access to Apple tokens: %', reach;
    END IF;
END $$;
ROLLBACK;

-- Staff role (step D10): invites, signs in and closes staff, and adds to the record of staff actions without reading or
-- changing it. No app role reaches the staff tables. The moderation role reads the record, names and roles only.
BEGIN;
DO $$
DECLARE
    other text;
    staff uuid := gen_random_uuid();
BEGIN
    IF has_table_privilege('wecan_staff', 'wecan.staff_accounts', 'DELETE')
       OR has_column_privilege('wecan_staff', 'wecan.staff_accounts', 'email', 'UPDATE')
       OR has_column_privilege('wecan_staff', 'wecan.staff_accounts', 'role', 'UPDATE')
       OR has_column_privilege('wecan_staff', 'wecan.staff_accounts', 'app_user_id', 'UPDATE')
       OR has_any_column_privilege('wecan_staff', 'wecan.staff_actions', 'SELECT, UPDATE')
       OR has_table_privilege('wecan_staff', 'wecan.staff_actions', 'DELETE, TRUNCATE')
       OR has_column_privilege('wecan_staff', 'wecan.staff_sessions', 'expires_at', 'UPDATE')
       OR has_column_privilege('wecan_staff', 'wecan.users', 'email', 'SELECT')
       OR has_column_privilege('wecan_staff', 'wecan.users', 'phone_number', 'SELECT')
       OR has_column_privilege('wecan_staff', 'wecan.users', 'password_hash', 'SELECT')
       OR has_any_column_privilege('wecan_staff', 'wecan.users', 'INSERT, UPDATE') THEN
        RAISE EXCEPTION 'wecan_staff has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v', 'p', 'm')
      AND c.relname NOT IN ('staff_accounts', 'staff_invitations', 'staff_sessions', 'staff_actions', 'users')
      AND (has_table_privilege('wecan_staff', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_staff', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_staff can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind = 'r' AND c.relname LIKE 'staff\_%'
      AND r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator', 'wecan_staff')
      AND NOT (r.rolname = 'wecan_moderation' AND c.relname IN ('staff_accounts', 'staff_actions'))
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to staff accounts: %', other;
    END IF;

    -- Not even the owner changes or empties the record of staff actions.
    INSERT INTO wecan.staff_accounts (id, email, normalized_email, name, role, created_at)
    VALUES (staff, 'check@example.invalid', 'CHECK@EXAMPLE.INVALID', 'Check', 2, now());
    INSERT INTO wecan.staff_actions (id, staff_id, kind, created_at) VALUES (gen_random_uuid(), staff, 4, now());
    BEGIN
        UPDATE wecan.staff_actions SET created_at = now() WHERE staff_id = staff;
        RAISE EXCEPTION 'A staff action was changed';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
    BEGIN
        DELETE FROM wecan.staff_actions WHERE staff_id = staff;
        RAISE EXCEPTION 'A staff action was deleted';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
    BEGIN
        TRUNCATE wecan.staff_actions;
        RAISE EXCEPTION 'The staff actions were emptied';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
    -- A decision about somebody always has a reason and a person behind it.
    BEGIN
        INSERT INTO wecan.staff_actions (id, staff_id, kind, subject_staff_id, created_at)
        VALUES (gen_random_uuid(), staff, 3, staff, now());
        RAISE EXCEPTION 'A staff account was closed without a reason';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
    BEGIN
        INSERT INTO wecan.staff_actions (id, kind, subject_staff_id, reason, created_at)
        VALUES (gen_random_uuid(), 3, staff, 'Nobody', now());
        RAISE EXCEPTION 'A staff account was closed by nobody';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
END $$;
ROLLBACK;

-- Moderation role (step D10, part 2): decides about reports and accounts. It reads the reported copies and no chat,
-- cannot change a contact, name, password or bio, and cannot change the record of what staff did.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF NOT has_column_privilege('wecan_moderation', 'wecan.reports', 'content_copy', 'SELECT')
       OR has_column_privilege('wecan_moderation', 'wecan.reports', 'reporter_id', 'UPDATE')
       OR has_column_privilege('wecan_moderation', 'wecan.reports', 'reason', 'UPDATE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.reports', 'INSERT')
       OR has_table_privilege('wecan_moderation', 'wecan.reports', 'DELETE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.report_cases', 'INSERT')
       OR has_table_privilege('wecan_moderation', 'wecan.report_cases', 'DELETE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.staff_actions', 'UPDATE')
       OR has_table_privilege('wecan_moderation', 'wecan.staff_actions', 'DELETE, TRUNCATE')
       OR has_column_privilege('wecan_moderation', 'wecan.staff_accounts', 'password_hash', 'SELECT')
       OR has_column_privilege('wecan_moderation', 'wecan.staff_accounts', 'authenticator_secret', 'SELECT')
       OR has_column_privilege('wecan_moderation', 'wecan.staff_accounts', 'email', 'SELECT')
       OR has_any_column_privilege('wecan_moderation', 'wecan.staff_accounts', 'INSERT, UPDATE')
       OR NOT has_column_privilege('wecan_moderation', 'wecan.feature_switches', 'is_on', 'UPDATE')
       OR has_column_privilege('wecan_moderation', 'wecan.feature_switches', 'feature', 'UPDATE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.feature_switches', 'INSERT')
       OR has_table_privilege('wecan_moderation', 'wecan.feature_switches', 'DELETE, TRUNCATE')
       OR has_column_privilege('wecan_moderation', 'wecan.users', 'password_hash', 'SELECT')
       OR has_column_privilege('wecan_moderation', 'wecan.users', 'security_stamp', 'SELECT')
       OR has_column_privilege('wecan_moderation', 'wecan.users', 'email', 'UPDATE')
       OR has_column_privilege('wecan_moderation', 'wecan.users', 'username', 'UPDATE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.users', 'INSERT')
       OR has_table_privilege('wecan_moderation', 'wecan.users', 'DELETE')
       OR has_column_privilege('wecan_moderation', 'wecan.user_profiles', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_moderation', 'wecan.user_profiles', 'date_of_birth', 'SELECT')
       OR has_any_column_privilege('wecan_moderation', 'wecan.user_profiles', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_moderation', 'wecan.discovery_profiles', 'bio', 'UPDATE')
       OR has_table_privilege('wecan_moderation', 'wecan.discovery_profiles', 'DELETE')
       OR has_column_privilege('wecan_moderation', 'wecan.account_restrictions', 'ends_at', 'UPDATE')
       OR has_table_privilege('wecan_moderation', 'wecan.account_restrictions', 'DELETE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.outbox_events', 'SELECT, UPDATE')
       OR has_table_privilege('wecan_moderation', 'wecan.user_sessions', 'DELETE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.user_sessions', 'INSERT')
       OR has_table_privilege('wecan_moderation', 'wecan.banned_words', 'DELETE')
       OR has_table_privilege('wecan_moderation', 'wecan.media_files', 'DELETE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.media_files', 'INSERT')
       OR has_column_privilege('wecan_moderation', 'wecan.media_files', 'owner_id', 'UPDATE')
       OR has_column_privilege('wecan_moderation', 'wecan.media_files', 'storage_key', 'UPDATE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.content_checks', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.communities', 'INSERT, UPDATE')
       OR has_table_privilege('wecan_moderation', 'wecan.communities', 'DELETE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.community_members', 'INSERT, UPDATE')
       OR has_table_privilege('wecan_moderation', 'wecan.community_members', 'DELETE')
       OR has_table_privilege('wecan_moderation', 'wecan.places', 'DELETE')
       OR has_column_privilege('wecan_moderation', 'wecan.places', 'source', 'UPDATE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.place_source_entries', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.place_covers', 'UPDATE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.place_categories', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.appeals', 'INSERT')
       OR has_table_privilege('wecan_moderation', 'wecan.appeals', 'DELETE')
       OR has_column_privilege('wecan_moderation', 'wecan.ban_identifiers', 'identifier_code', 'SELECT')
       OR has_any_column_privilege('wecan_moderation', 'wecan.ban_identifiers', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.ban_records', 'INSERT, UPDATE')
       OR has_any_column_privilege('wecan_moderation', 'wecan.sign_up_reviews', 'INSERT')
       OR has_table_privilege('wecan_moderation', 'wecan.sign_up_reviews', 'DELETE') THEN
        RAISE EXCEPTION 'wecan_moderation has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v', 'p', 'm')
      AND c.relname NOT IN ('staff_queue', 'report_cases', 'reports', 'staff_accounts', 'staff_actions', 'users',
                            'user_profiles', 'discovery_profiles', 'account_restrictions', 'account_notices',
                            'outbox_events', 'user_sessions', 'password_reset_tokens', 'user_security_events',
                            'banned_words', 'feature_switches',
                            'media_files', 'content_checks', 'communities', 'community_members',
                            'places', 'place_source_entries', 'place_corrections', 'place_covers', 'place_categories',
                            'area_choices', 'appeals', 'ban_records', 'ban_identifiers', 'sign_up_reviews')
      AND (has_table_privilege('wecan_moderation', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_moderation', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_moderation can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan'
      AND c.relname IN ('staff_queue', 'report_cases', 'account_restrictions', 'account_notices', 'appeals',
                        'ban_records', 'ban_identifiers', 'sign_up_reviews')
      AND r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator', 'wecan_moderation')
      AND NOT (r.rolname IN ('wecan_notifications', 'wecan_account_deletion') AND c.relname = 'account_notices')
      AND NOT (r.rolname = 'wecan_account_deletion' AND c.relname IN ('appeals', 'sign_up_reviews'))
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to the work of staff: %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || f.proname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.proname IN ('staff_may_handle', 'remove_reported_content', 'join_report_case',
                                                'raise_report_case', 'claim_staff_alerts', 'forget_photos',
                                                'apply_account_restriction', 'restriction_in_force', 'send_appeal',
                                                'forget_ended_ban', 'contacts_of_banned', 'keep_ban_codes', 'ban_match',
                                                'ask_sign_up_review', 'note_banned_number', 'forget_old_records')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname <> 'wecan_owner'
      AND NOT (r.rolname = 'wecan_moderation' AND f.proname IN ('staff_may_handle', 'remove_reported_content',
                                                                     'forget_old_records'))
      AND NOT (r.rolname = 'wecan_accounts' AND f.proname IN ('ban_match', 'ask_sign_up_review', 'note_banned_number'))
      AND NOT (r.rolname = 'wecan_staff' AND f.proname = 'claim_staff_alerts')
      AND NOT (r.rolname = 'wecan_account_deletion' AND f.proname IN ('forget_photos', 'restriction_in_force', 'send_appeal',
                                                                           'contacts_of_banned', 'keep_ban_codes'))
      AND has_function_privilege(r.oid, f.oid, 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected moderation function access: %', other;
    END IF;

    -- A decision about a person needs the person, a member of the team and a reason.
    BEGIN
        INSERT INTO wecan.staff_actions (id, kind, reason, created_at, rule)
        VALUES (gen_random_uuid(), 10, 'Nobody', now(), 1);
        RAISE EXCEPTION 'A ban of nobody by nobody was recorded';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
END $$;
ROLLBACK;

-- Photos (step D6): the role of a person's own photos cannot approve one or change what it shows, and reaches nothing
-- else. Only the photos, moderation and account deletion roles touch photos. A row that disappears always leaves its
-- files to be deleted.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF NOT has_column_privilege('wecan_photos', 'wecan.media_files', 'position', 'UPDATE')
       OR has_column_privilege('wecan_photos', 'wecan.media_files', 'state', 'UPDATE')
       OR has_column_privilege('wecan_photos', 'wecan.media_files', 'shows_face', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_photos', 'wecan.media_files', 'storage_key', 'UPDATE')
       OR has_column_privilege('wecan_photos', 'wecan.media_files', 'decided_by', 'INSERT, UPDATE') THEN
        RAISE EXCEPTION 'wecan_photos has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v', 'p', 'm')
      AND c.relname NOT IN ('media_files', 'media_removals')
      AND (has_table_privilege('wecan_photos', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_photos', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_photos can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relname IN ('media_files', 'media_removals', 'covers')
      AND r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator')
      AND NOT (r.rolname = 'wecan_photos' AND c.relname <> 'covers')
      AND NOT (r.rolname IN ('wecan_events', 'wecan_communities') AND c.relname = 'covers')
      AND NOT (r.rolname = 'wecan_moderation' AND c.relname = 'media_files')
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to photos: %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || f.proname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.proname IN ('main_photo', 'lock_photos', 'remove_photo', 'is_reported_photo',
                                                'remove_media_files', 'hide_without_photo', 'shown_cover', 'cover_subject',
                                                'lock_cover_subject', 'end_covers')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname <> 'wecan_owner'
      AND NOT (r.rolname = 'wecan_photos' AND f.proname IN ('main_photo', 'lock_photos', 'remove_photo',
                                                            'is_reported_photo', 'lock_cover_subject'))
      AND NOT (r.rolname = 'wecan_moderation' AND f.proname IN ('main_photo', 'lock_photos', 'remove_photo',
                                                                'cover_subject'))
      AND NOT (r.rolname IN ('wecan_discovery_profile', 'wecan_people', 'wecan_connections', 'wecan_chat', 'wecan_now',
                             'wecan_activities', 'wecan_communities', 'wecan_events', 'wecan_opportunities',
                             'wecan_notifications')
               AND f.proname = 'main_photo')
      AND has_function_privilege(r.oid, f.oid, 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected photo function access: %', other;
    END IF;
END $$;
ROLLBACK;

-- People (step D7): a role that only reads. It never reaches a birth date, a full name, a contact, a block or the words
-- of a request, and nobody else learns distances. The view hides an age that its holder does not show.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v', 'p', 'm')
      AND (has_table_privilege('wecan_people', c.oid, 'INSERT, UPDATE, DELETE, TRUNCATE')
           OR has_any_column_privilege('wecan_people', c.oid, 'INSERT, UPDATE')
           OR (c.relname NOT IN ('visible_people', 'shown_photos', 'area_choices', 'user_intents', 'user_interests',
                                 'user_languages', 'discovery_profiles', 'connections', 'people_choices')
               AND has_any_column_privilege('wecan_people', c.oid, 'SELECT')));
    IF other IS NOT NULL OR has_column_privilege('wecan_people', 'wecan.discovery_profiles', 'bio', 'SELECT')
       OR has_column_privilege('wecan_people', 'wecan.discovery_profiles', 'visible_since', 'SELECT')
       OR has_column_privilege('wecan_people', 'wecan.connections', 'introduction', 'SELECT')
       OR has_column_privilege('wecan_people', 'wecan.people_choices', 'wants_contact', 'SELECT') THEN
        RAISE EXCEPTION 'wecan_people reaches more than it should: %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relname IN ('visible_people', 'shown_photos')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname NOT IN ('wecan_owner', 'wecan_people', 'wecan_writer', 'wecan_migrator')
      AND NOT (r.rolname IN ('wecan_connections', 'wecan_chat', 'wecan_now', 'wecan_activities',
                             'wecan_communities', 'wecan_events', 'wecan_opportunities',
                             'wecan_notifications')
               AND c.relname = 'shown_photos')
      AND has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to what people show: %', other;
    END IF;
    SELECT string_agg(r.rolname, ', ') INTO other
    FROM pg_roles r
    WHERE r.rolname LIKE 'wecan\_%' AND r.rolname NOT IN ('wecan_owner', 'wecan_people')
      AND (has_function_privilege(r.oid, 'wecan.area_distances(text)', 'EXECUTE')
           OR (r.rolname NOT IN ('wecan_now', 'wecan_activities', 'wecan_communities', 'wecan_events',
                                 'wecan_opportunities')
               AND has_function_privilege(r.oid, 'wecan.profile_setup(uuid)', 'EXECUTE')));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to distances or to the setup of a profile: %', other;
    END IF;

    -- Kathmandu and Pokhara are about 145 km apart, the same both ways, and a district has no distance.
    IF (SELECT round(km) FROM wecan.area_distances('np-kaski-pokhara') WHERE area_code = 'np-kathmandu-kathmandu')
           NOT BETWEEN 135 AND 155
       OR (SELECT abs(o.km - b.km) > 0.001
           FROM wecan.area_distances('np-kaski-pokhara') o, wecan.area_distances('np-kathmandu-kathmandu') b
           WHERE o.area_code = 'np-kathmandu-kathmandu' AND b.area_code = 'np-kaski-pokhara')
       OR (SELECT count(*) FROM wecan.area_distances('np-kaski-pokhara')) <> 753
       OR EXISTS (SELECT FROM wecan.area_distances('np-kaski')) THEN
        RAISE EXCEPTION 'a distance is wrong';
    END IF;
END $$;
ROLLBACK;

-- WE CAN NOW (step D8): the role keeps sessions and invitations. It closes a session, or makes it longer, only through
-- the functions that also take care of what belongs to it, and reaches no message, contact, birth date, bio or the words of a request.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF has_column_privilege('wecan_now', 'wecan.now_sessions', 'closed_at', 'UPDATE')
       OR has_column_privilege('wecan_now', 'wecan.now_sessions', 'ends_at', 'UPDATE')
       OR has_column_privilege('wecan_now', 'wecan.now_sessions', 'user_id', 'UPDATE')
       OR has_column_privilege('wecan_now', 'wecan.now_invitations', 'inviter_id', 'UPDATE')
       OR has_table_privilege('wecan_now', 'wecan.now_invitations', 'DELETE')
       OR has_any_column_privilege('wecan_now', 'wecan.outbox_events', 'SELECT, UPDATE')
       OR has_table_privilege('wecan_now', 'wecan.outbox_events', 'DELETE')
       OR has_column_privilege('wecan_now', 'wecan.users', 'email', 'SELECT')
       OR has_column_privilege('wecan_now', 'wecan.users', 'phone_number', 'SELECT')
       OR has_column_privilege('wecan_now', 'wecan.user_profiles', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_now', 'wecan.user_profiles', 'date_of_birth', 'SELECT')
       OR has_column_privilege('wecan_now', 'wecan.discovery_profiles', 'bio', 'SELECT')
       OR has_column_privilege('wecan_now', 'wecan.connections', 'introduction', 'SELECT') THEN
        RAISE EXCEPTION 'wecan_now has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v', 'p', 'm')
      AND ((c.relname NOT IN ('now_sessions', 'now_invitations', 'outbox_events')
            AND (has_table_privilege('wecan_now', c.oid, 'INSERT, UPDATE, DELETE, TRUNCATE')
                 OR has_any_column_privilege('wecan_now', c.oid, 'INSERT, UPDATE')))
           OR (c.relname NOT IN ('now_sessions', 'now_invitations', 'discovery_profiles', 'user_intents',
                                 'connections', 'users', 'user_profiles', 'shown_photos', 'area_choices',
                                 'activity_categories', 'conversation_links')
               AND has_any_column_privilege('wecan_now', c.oid, 'SELECT')));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_now can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relname IN ('now_sessions', 'now_invitations')
      AND r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator', 'wecan_now', 'wecan_account_deletion')
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to WE CAN NOW: %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || f.proname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.proname IN ('hold_account', 'lock_visibility', 'close_now_session',
                                                  'extend_now_session', 'end_now_when_hidden',
                                                  'end_now_with_account', 'signal_now_session',
                                                  'signal_now_invitation')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname <> 'wecan_owner'
      AND NOT (r.rolname = 'wecan_now' AND f.proname NOT LIKE 'end\_%' AND f.proname NOT LIKE 'signal\_%')
      AND NOT (r.rolname IN ('wecan_activities', 'wecan_communities', 'wecan_events', 'wecan_opportunities',
                             'wecan_band')
               AND f.proname = 'hold_account')
      AND NOT (r.rolname = 'wecan_opportunities' AND f.proname = 'lock_visibility')
      AND has_function_privilege(r.oid, f.oid, 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected WE CAN NOW function access: %', other;
    END IF;
END $$;
ROLLBACK;

-- Activities (step D9): the role keeps activities and their members. It closes one only through the function that also
-- closes what belongs to it, and reaches no message, contact, birth date, block, bio or the words of a request.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF has_column_privilege('wecan_activities', 'wecan.activities', 'closed_at', 'UPDATE')
       OR has_column_privilege('wecan_activities', 'wecan.activities', 'removed_at', 'UPDATE')
       OR has_column_privilege('wecan_activities', 'wecan.activities', 'host_id', 'UPDATE')
       OR has_column_privilege('wecan_activities', 'wecan.activities', 'state', 'INSERT')
       OR has_column_privilege('wecan_activities', 'wecan.activity_members', 'user_id', 'UPDATE')
       OR has_any_column_privilege('wecan_activities', 'wecan.outbox_events', 'SELECT, UPDATE')
       OR has_table_privilege('wecan_activities', 'wecan.outbox_events', 'DELETE')
       OR has_column_privilege('wecan_activities', 'wecan.users', 'email', 'SELECT')
       OR has_column_privilege('wecan_activities', 'wecan.users', 'phone_number', 'SELECT')
       OR has_column_privilege('wecan_activities', 'wecan.user_profiles', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_activities', 'wecan.user_profiles', 'date_of_birth', 'SELECT')
       OR has_column_privilege('wecan_activities', 'wecan.connections', 'introduction', 'SELECT')
       OR has_column_privilege('wecan_activities', 'wecan.conversations', 'low_id', 'SELECT') THEN
        RAISE EXCEPTION 'wecan_activities has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v', 'p', 'm')
      AND ((c.relname NOT IN ('activities', 'activity_members', 'outbox_events')
            AND (has_table_privilege('wecan_activities', c.oid, 'INSERT, UPDATE, DELETE, TRUNCATE')
                 OR has_any_column_privilege('wecan_activities', c.oid, 'INSERT, UPDATE')))
           OR (c.relname NOT IN ('activities', 'activity_members', 'connections', 'users', 'user_profiles',
                                 'shown_photos', 'area_choices', 'activity_categories', 'conversations')
               AND has_any_column_privilege('wecan_activities', c.oid, 'SELECT')));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_activities can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relname IN ('activities', 'activity_members')
      AND r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator', 'wecan_activities',
                            'wecan_account_deletion')
      AND NOT (r.rolname = 'wecan_chat' AND c.relname = 'activities')
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to activities: %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || f.proname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.proname IN ('open_group_chat', 'join_group_chat', 'leave_group_chat',
                                                  'close_group_chat', 'close_activity', 'end_activities_with_account',
                                                  'stops_seeing')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname <> 'wecan_owner'
      AND NOT (r.rolname = 'wecan_activities' AND f.proname NOT IN ('end_activities_with_account', 'stops_seeing'))
      AND NOT (r.rolname IN ('wecan_chat', 'wecan_communities') AND f.proname = 'stops_seeing')
      AND has_function_privilege(r.oid, f.oid, 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected Activities function access: %', other;
    END IF;
END $$;
ROLLBACK;

-- Communities (step D11): the role keeps communities and their members, but opens none: staff do that through a function
-- of their own role. It reaches no message, contact, birth date, block, bio, or the words of a request.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF has_column_privilege('wecan_communities', 'wecan.communities', 'state', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_communities', 'wecan.communities', 'opened_at', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_communities', 'wecan.communities', 'closed_at', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_communities', 'wecan.communities', 'removed_at', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_communities', 'wecan.communities', 'refusal', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_communities', 'wecan.communities', 'founder_id', 'UPDATE')
       OR has_column_privilege('wecan_communities', 'wecan.community_members', 'user_id', 'UPDATE')
       OR has_column_privilege('wecan_communities', 'wecan.community_posts', 'author_id', 'UPDATE')
       OR has_column_privilege('wecan_communities', 'wecan.community_replies', 'author_id', 'UPDATE')
       OR has_table_privilege('wecan_communities', 'wecan.community_replies', 'DELETE')
       OR has_any_column_privilege('wecan_communities', 'wecan.outbox_events', 'SELECT, UPDATE')
       OR has_table_privilege('wecan_communities', 'wecan.outbox_events', 'DELETE')
       OR has_column_privilege('wecan_communities', 'wecan.users', 'email', 'SELECT')
       OR has_column_privilege('wecan_communities', 'wecan.users', 'phone_number', 'SELECT')
       OR has_column_privilege('wecan_communities', 'wecan.user_profiles', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_communities', 'wecan.user_profiles', 'date_of_birth', 'SELECT')
       OR has_column_privilege('wecan_communities', 'wecan.connections', 'introduction', 'SELECT') THEN
        RAISE EXCEPTION 'wecan_communities has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v', 'p', 'm')
      AND ((c.relname NOT IN ('communities', 'community_members', 'community_posts', 'community_replies',
                              'outbox_events')
            AND (has_table_privilege('wecan_communities', c.oid, 'INSERT, UPDATE, DELETE, TRUNCATE')
                 OR has_any_column_privilege('wecan_communities', c.oid, 'INSERT, UPDATE')))
           OR (c.relname NOT IN ('communities', 'community_members', 'community_posts', 'community_replies',
                                 'connections', 'users', 'user_profiles', 'shown_photos', 'covers', 'area_choices',
                                 'activity_categories')
               AND has_any_column_privilege('wecan_communities', c.oid, 'SELECT')));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_communities can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relname IN ('communities', 'community_members', 'content_checks', 'community_posts',
                                                  'community_replies')
      AND r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator', 'wecan_account_deletion',
                            'wecan_moderation')
      AND NOT (r.rolname = 'wecan_communities' AND c.relname <> 'content_checks')
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to communities: %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || f.proname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.proname IN ('send_check', 'withdraw_check', 'decide_check', 'propose_change', 'withdraw_change',
                                                  'waiting_change', 'expire_event_change', 'apply_change', 'takes_part',
                                                  'guard_checked_content', 'guard_checked_skills',
                                                  'note_checked_venue', 'drop_community_change', 'close_community',
                                                  'settle_community_requests', 'name_community_owner',
                                                  'end_communities_with_account', 'sees_community',
                                                  'reads_community', 'may_link_community', 'community_link')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname <> 'wecan_owner'
      AND NOT (r.rolname = 'wecan_communities'
               AND f.proname IN ('send_check', 'close_community', 'settle_community_requests', 'sees_community',
                                 'reads_community'))
      AND NOT (r.rolname IN ('wecan_activities', 'wecan_events', 'wecan_opportunities')
               AND f.proname IN ('may_link_community', 'community_link'))
      AND NOT (r.rolname IN ('wecan_events', 'wecan_opportunities') AND f.proname = 'send_check')
      AND NOT (r.rolname IN ('wecan_communities', 'wecan_events', 'wecan_opportunities')
               AND f.proname IN ('propose_change', 'withdraw_change', 'waiting_change'))
      AND NOT (r.rolname = 'wecan_events' AND f.proname = 'expire_event_change')
      AND NOT (r.rolname = 'wecan_moderation' AND f.proname IN ('decide_check', 'name_community_owner'))
      AND has_function_privilege(r.oid, f.oid, 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected Communities function access: %', other;
    END IF;
END $$;
ROLLBACK;

-- Events (step D12): the role keeps events, registrations and updates, but cannot change the state of an event: functions
-- publish, close and send one to staff. It reaches no message, contact, birth date, block, bio or connection.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF has_column_privilege('wecan_events', 'wecan.events', 'state', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_events', 'wecan.events', 'published_at', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_events', 'wecan.events', 'closed_at', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_events', 'wecan.events', 'removed_at', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_events', 'wecan.events', 'refusal', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_events', 'wecan.events', 'organizer_id', 'UPDATE')
       OR has_column_privilege('wecan_events', 'wecan.event_registrations', 'user_id', 'UPDATE')
       OR has_any_column_privilege('wecan_events', 'wecan.event_updates', 'UPDATE')
       OR has_table_privilege('wecan_events', 'wecan.event_updates', 'DELETE')
       OR has_any_column_privilege('wecan_events', 'wecan.outbox_events', 'SELECT, UPDATE')
       OR has_table_privilege('wecan_events', 'wecan.outbox_events', 'DELETE')
       OR has_column_privilege('wecan_events', 'wecan.users', 'email', 'SELECT')
       OR has_column_privilege('wecan_events', 'wecan.users', 'phone_number', 'SELECT')
       OR has_column_privilege('wecan_events', 'wecan.user_profiles', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_events', 'wecan.user_profiles', 'date_of_birth', 'SELECT') THEN
        RAISE EXCEPTION 'wecan_events has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v', 'p', 'm')
      AND ((c.relname NOT IN ('events', 'event_registrations', 'event_updates', 'outbox_events')
            AND (has_table_privilege('wecan_events', c.oid, 'INSERT, UPDATE, DELETE, TRUNCATE')
                 OR has_any_column_privilege('wecan_events', c.oid, 'INSERT, UPDATE')))
           OR (c.relname NOT IN ('events', 'event_registrations', 'event_updates', 'users', 'user_profiles',
                                 'shown_photos', 'covers', 'area_choices', 'activity_categories')
               AND has_any_column_privilege('wecan_events', c.oid, 'SELECT')));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_events can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relname IN ('events', 'event_registrations', 'event_updates')
      AND r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator', 'wecan_events')
      AND NOT (r.rolname = 'wecan_account_deletion' AND c.relname <> 'event_updates')
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to events: %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || f.proname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.proname IN ('reminder_time', 'publish_event', 'checks_events_of', 'expire_event_check',
                                                  'close_event',
                                                  'end_events_with_account')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname <> 'wecan_owner'
      AND NOT (r.rolname = 'wecan_events' AND f.proname IN ('publish_event', 'checks_events_of', 'expire_event_check',
                                                               'close_event'))
      AND has_function_privilege(r.oid, f.oid, 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected Events function access: %', other;
    END IF;
END $$;
ROLLBACK;

-- Places (step D13): the role reads the listed places and nothing about people. It changes them only through a refresh.
BEGIN;
DO $$
DECLARE
    other text;
    turn uuid;
    result record;
BEGIN
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v', 'p', 'm')
      AND (has_table_privilege('wecan_places', c.oid, 'INSERT, DELETE, TRUNCATE')
           OR has_any_column_privilege('wecan_places', c.oid, 'INSERT')
           OR (c.relname <> 'place_refreshes' AND has_any_column_privilege('wecan_places', c.oid, 'UPDATE'))
           OR (c.relname NOT IN ('listed_places', 'place_categories', 'area_choices', 'place_refreshes')
               AND has_any_column_privilege('wecan_places', c.oid, 'SELECT')));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_places can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan'
      AND c.relname IN ('places', 'place_source_entries', 'place_corrections', 'place_refreshes', 'listed_places',
                        'place_covers', 'area_shapes')
      AND r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator')
      AND NOT (r.rolname = 'wecan_places' AND c.relname IN ('listed_places', 'place_refreshes'))
      AND NOT (r.rolname = 'wecan_moderation' AND c.relname IN ('places', 'place_source_entries', 'place_corrections',
                                                                  'place_covers'))
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to places: %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || f.proname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.proname IN ('area_at', 'show_places', 'begin_place_refresh', 'refresh_places',
                                                'place_name', 'plan_place', 'shown_place', 'tell_hosts_of_hidden_place',
                                                'keep_place_cover_files')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname <> 'wecan_owner'
      AND NOT (r.rolname = 'wecan_places' AND f.proname IN ('begin_place_refresh', 'refresh_places', 'place_name'))
      AND NOT (r.rolname = 'wecan_moderation' AND f.proname IN ('area_at', 'show_places'))
      AND NOT (r.rolname IN ('wecan_activities', 'wecan_events') AND f.proname IN ('plan_place', 'shown_place'))
      AND has_function_privilege(r.oid, f.oid, 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected Places function access: %', other;
    END IF;

    -- Every area has an outline that holds a position of its own. Neighbouring countries belong to no area, and a national
    -- park between municipalities belongs to the nearest one.
    IF EXISTS (SELECT FROM wecan.area_choices a
               WHERE NOT EXISTS (SELECT FROM wecan.area_shapes s WHERE s.area_code = a.code))
       OR wecan.area_at(27.7045, 85.3075) IS DISTINCT FROM 'np-kathmandu-kathmandu'
       OR wecan.area_at(28.2096, 83.9560) IS DISTINCT FROM 'np-kaski-pokhara'
       OR wecan.area_at(28.6139, 77.2090) IS NOT NULL OR wecan.area_at(26.9800, 84.8500) IS NOT NULL
       OR wecan.area_at(27.5000, 84.3750) IS NULL THEN
        RAISE EXCEPTION 'a position has the wrong area';
    END IF;

    -- One refresh at a time, and a closed one cannot be used again.
    turn := wecan.begin_place_refresh('6 days', '6 hours', now());
    IF turn IS NULL OR wecan.begin_place_refresh('6 days', '6 hours', now()) IS NOT NULL THEN
        RAISE EXCEPTION 'two refreshes could run at once';
    END IF;
    SELECT * INTO result FROM wecan.refresh_places(turn, ARRAY['node/1', 'node/2'], ARRAY[
        '{"name": "A", "category": "cafe", "address": null, "latitude": 27.7045, "longitude": 85.3075,
          "openingHours": null, "facilities": ["wifi"]}',
        '{"name": "B", "category": "cafe", "address": null, "latitude": 28.6139, "longitude": 77.209,
          "openingHours": null, "facilities": []}']::jsonb[], now());
    IF result.new_outcome <> 1 OR result.new_added <> 1 OR (SELECT count(*) FROM wecan.listed_places) <> 1 THEN
        RAISE EXCEPTION 'a refresh listed the wrong places';
    END IF;
    BEGIN
        PERFORM wecan.refresh_places(turn, ARRAY['node/3'], ARRAY['{}']::jsonb[], now());
        RAISE EXCEPTION 'a refresh ran twice' USING ERRCODE = 'assert_failure';
    EXCEPTION WHEN raise_exception THEN NULL;
    END;

    -- An empty or much too small reading changes nothing.
    turn := wecan.begin_place_refresh('0 days', '0 hours', now() + interval '1 second');
    SELECT * INTO result FROM wecan.refresh_places(turn, '{}', '{}', now());
    IF result.new_outcome <> 2 OR (SELECT count(*) FROM wecan.listed_places) <> 1 THEN
        RAISE EXCEPTION 'an empty reading took places away';
    END IF;
END $$;
ROLLBACK;

-- Opportunities (step D14): the role keeps listings, but cannot change the state of one: functions close it and send it to
-- staff, and a trigger sends a changed text back. It reaches no message, contact, birth date, block, bio or connection.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF has_column_privilege('wecan_opportunities', 'wecan.opportunities', 'state', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_opportunities', 'wecan.opportunities', 'published_at', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_opportunities', 'wecan.opportunities', 'closed_at', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_opportunities', 'wecan.opportunities', 'removed_at', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_opportunities', 'wecan.opportunities', 'refusal', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_opportunities', 'wecan.opportunities', 'publisher_id', 'UPDATE')
       OR has_column_privilege('wecan_opportunities', 'wecan.opportunity_applications', 'applicant_id', 'UPDATE')
       OR has_column_privilege('wecan_opportunities', 'wecan.opportunity_applications', 'opportunity_id', 'UPDATE')
       OR has_any_column_privilege('wecan_opportunities', 'wecan.outbox_events', 'SELECT, UPDATE')
       OR has_table_privilege('wecan_opportunities', 'wecan.outbox_events', 'DELETE')
       OR has_column_privilege('wecan_opportunities', 'wecan.users', 'email', 'SELECT')
       OR has_column_privilege('wecan_opportunities', 'wecan.users', 'phone_number', 'SELECT')
       OR has_column_privilege('wecan_opportunities', 'wecan.user_profiles', 'full_name', 'SELECT')
       OR has_column_privilege('wecan_opportunities', 'wecan.user_profiles', 'date_of_birth', 'SELECT') THEN
        RAISE EXCEPTION 'wecan_opportunities has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v', 'p', 'm')
      AND ((c.relname NOT IN ('opportunities', 'opportunity_skills', 'opportunity_applications', 'outbox_events')
            AND (has_table_privilege('wecan_opportunities', c.oid, 'INSERT, UPDATE, DELETE, TRUNCATE')
                 OR has_any_column_privilege('wecan_opportunities', c.oid, 'INSERT, UPDATE')))
           OR (c.relname NOT IN ('opportunities', 'opportunity_skills', 'opportunity_applications',
                                 'opportunity_categories', 'skills', 'users', 'user_profiles', 'shown_photos',
                                 'area_choices', 'conversation_links')
               AND has_any_column_privilege('wecan_opportunities', c.oid, 'SELECT')));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_opportunities can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relname IN ('opportunities', 'opportunity_skills', 'opportunity_applications')
      AND r.rolname LIKE 'wecan\_%'
      AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator', 'wecan_opportunities')
      AND NOT (r.rolname = 'wecan_account_deletion' AND c.relname IN ('opportunities', 'opportunity_applications'))
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to opportunities: %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || f.proname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.proname IN ('expire_opportunity_check', 'close_opportunity',
                                                  'end_opportunities_with_account', 'withdraw_applications',
                                                  'end_applications_with_account')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname <> 'wecan_owner'
      AND NOT (r.rolname = 'wecan_opportunities' AND f.proname IN ('expire_opportunity_check', 'close_opportunity',
                                                                       'withdraw_applications'))
      AND has_function_privilege(r.oid, f.oid, 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected Opportunities function access: %', other;
    END IF;
END $$;
ROLLBACK;

-- Search (step D15): both sides bring words into the same form, whatever the locale of the database, and nothing that is
-- typed can act as an operator. Only the roles of the five lists may build a query.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF array_to_tsvector(wecan.words_in('Café, CAFE! c''est-à-dire')) <> $w$'a' 'c' 'cafe' 'dire' 'est'$w$::tsvector THEN
        RAISE EXCEPTION 'a word keeps its accents, capitals or signs';
    END IF;
    IF wecan.words_in('सङ्गीत') <> wecan.words_in('संगित') OR wecan.words_in('विशेष') <> wecan.words_in('बिसेस')
       OR wecan.words_in('काठमाडौँ।') <> wecan.words_in('काठमाडौं') THEN
        RAISE EXCEPTION 'two spellings of a Nepali word differ';
    END IF;
    IF wecan.search_query('!!') IS NOT NULL OR numnode(wecan.search_query('tea')) <> 1
       OR numnode(wecan.search_query('a'' | !b:* & (c <-> \d')) <> 7 THEN
        RAISE EXCEPTION 'a sign acted as an operator';
    END IF;
    SELECT string_agg(r.rolname || ' ' || f.proname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.proname IN ('words_in', 'search_query', 'search_words', 'keep_search_words')
      AND r.rolname LIKE 'wecan\_%' AND r.rolname <> 'wecan_owner'
      AND NOT (f.proname = 'search_query' AND r.rolname IN ('wecan_activities', 'wecan_events', 'wecan_communities',
                                                            'wecan_places', 'wecan_opportunities'))
      AND has_function_privilege(r.oid, f.oid, 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected search function access: %', other;
    END IF;
END $$;
ROLLBACK;

-- Fitness bands: their role keeps the permissions and the band, adds to the consent history and reaches nothing else. No
-- other role reads what it keeps, and only it and the account deletion may delete everything.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    IF NOT has_column_privilege('wecan_band', 'wecan.user_consents', 'action', 'INSERT')
       OR has_any_column_privilege('wecan_band', 'wecan.user_consents', 'SELECT, UPDATE')
       OR has_table_privilege('wecan_band', 'wecan.user_consents', 'DELETE')
       OR has_any_column_privilege('wecan_band', 'wecan.consent_documents', 'INSERT, UPDATE')
       OR has_column_privilege('wecan_band', 'wecan.band_permissions', 'user_id', 'UPDATE')
       OR has_column_privilege('wecan_band', 'wecan.band_connections', 'user_id', 'UPDATE')
       OR has_column_privilege('wecan_band', 'wecan.band_connections', 'connection_id', 'UPDATE')
       OR has_column_privilege('wecan_band', 'wecan.band_steps', 'user_id', 'UPDATE')
       OR has_column_privilege('wecan_band', 'wecan.band_heart_rates', 'user_id', 'UPDATE')
       OR has_table_privilege('wecan_band', 'wecan.band_steps', 'DELETE')
       OR has_table_privilege('wecan_band', 'wecan.band_heart_rates', 'DELETE') THEN
        RAISE EXCEPTION 'wecan_band has the wrong privileges';
    END IF;
    SELECT string_agg(c.relname, ', ') INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v') AND c.relname NOT LIKE 'band\_%'
      AND c.relname NOT IN ('consent_documents', 'user_consents')
      AND (has_table_privilege('wecan_band', c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege('wecan_band', c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'wecan_band can reach %', other;
    END IF;
    SELECT string_agg(r.rolname || ' ' || c.relname, ', ') INTO other
    FROM pg_roles r CROSS JOIN pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v') AND c.relname LIKE 'band\_%'
      AND r.rolname LIKE 'wecan\_%' AND r.rolname NOT IN ('wecan_owner', 'wecan_writer', 'wecan_migrator', 'wecan_band')
      AND (has_table_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE, DELETE')
           OR has_any_column_privilege(r.oid, c.oid, 'SELECT, INSERT, UPDATE'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected access to bands: %', other;
    END IF;
    SELECT string_agg(r.rolname, ', ') INTO other
    FROM pg_roles r
    WHERE r.rolname LIKE 'wecan\_%' AND r.rolname NOT IN ('wecan_owner', 'wecan_band', 'wecan_account_deletion')
      AND has_function_privilege(r.oid, 'wecan.delete_band_data(uuid)', 'EXECUTE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'unexpected right to delete bands: %', other;
    END IF;
END $$;
ROLLBACK;

-- Launch checks (step D16): a function that runs with the owner's rights names its own search path, so nobody can slip
-- in an object of their own, and only the roles it was granted to may call it. No table is open to everybody.
BEGIN;
DO $$
DECLARE
    other text;
BEGIN
    SELECT string_agg(f.proname, ', ' ORDER BY f.proname) INTO other
    FROM pg_proc f JOIN pg_namespace n ON n.oid = f.pronamespace
    WHERE n.nspname = 'wecan' AND f.prosecdef
      AND (has_function_privilege('public', f.oid, 'EXECUTE')
           OR NOT EXISTS (SELECT FROM unnest(f.proconfig) c WHERE c LIKE 'search\_path=pg\_catalog, %pg\_temp'));
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'functions with the rights of the owner are not closed: %', other;
    END IF;
    SELECT string_agg(c.relname, ', ' ORDER BY c.relname) INTO other
    FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'wecan' AND c.relkind IN ('r', 'v', 'm', 'p')
      AND has_table_privilege('public', c.oid, 'SELECT, INSERT, UPDATE, DELETE');
    IF other IS NOT NULL THEN
        RAISE EXCEPTION 'tables open to everybody: %', other;
    END IF;
END $$;
ROLLBACK;

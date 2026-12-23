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
    SELECT id INTO STRICT document FROM wecan.consent_documents WHERE document_type = 'marketing';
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
    UPDATE wecan.users SET status = 3 WHERE id = alice;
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
-- Registration may edit draft fields only. Test the same grants used by the local API.
SET LOCAL ROLE wecan_registration;
DO $$
BEGIN
    IF has_column_privilege('wecan.users', 'password_hash', 'SELECT')
       OR has_column_privilege('wecan.users', 'username', 'UPDATE')
       OR has_column_privilege('wecan.pending_registrations', 'expires_at', 'UPDATE')
       OR has_column_privilege('wecan.registration_tokens', 'expires_at', 'UPDATE')
       OR has_table_privilege('wecan.username_holds', 'INSERT')
       OR has_table_privilege('wecan.pending_registrations', 'DELETE') THEN
        RAISE EXCEPTION 'Registration role has excessive privileges';
    END IF;
END $$;
ROLLBACK;

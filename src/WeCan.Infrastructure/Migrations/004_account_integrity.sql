BEGIN;
SET LOCAL lock_timeout = '5s';
LOCK TABLE wecan.users, wecan.user_profiles IN ACCESS EXCLUSIVE MODE;

-- Stop instead of resolving unexpected intermediate writes automatically.
DO $$
BEGIN
    IF EXISTS (
        SELECT FROM wecan.users u LEFT JOIN wecan.user_profiles p ON p.user_id = u.id
        WHERE u.issuer IS NULL OR p.user_id IS NULL OR p.display_name IS DISTINCT FROM u.display_name
           OR u.is_suspended <> (u.status <> 1)
    ) THEN
        RAISE EXCEPTION 'Review accounts changed during the legacy provisioning freeze';
    END IF;
END $$;

UPDATE wecan.users
SET security_stamp = coalesce(security_stamp, gen_random_uuid()::text),
    concurrency_stamp = coalesce(concurrency_stamp, gen_random_uuid()::text)
WHERE security_stamp IS NULL OR concurrency_stamp IS NULL;

ALTER TABLE wecan.users
    ALTER COLUMN security_stamp SET NOT NULL,
    ALTER COLUMN concurrency_stamp SET NOT NULL;

-- Keep rollback readers consistent. Writes to legacy copies alone are rejected.
CREATE FUNCTION wecan.mirror_legacy_account() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.is_suspended IS DISTINCT FROM OLD.is_suspended AND NEW.status = OLD.status THEN
        RAISE EXCEPTION 'Update account status instead' USING ERRCODE = '23514';
    END IF;
    NEW.is_suspended := NEW.status <> 1;
    IF NEW.display_name IS DISTINCT FROM OLD.display_name AND NOT EXISTS (
        SELECT FROM wecan.user_profiles p WHERE p.user_id = NEW.id AND p.display_name = NEW.display_name
    ) THEN
        RAISE EXCEPTION 'Update the profile instead' USING ERRCODE = '23514';
    END IF;
    IF OLD.username IS NOT NULL AND NEW.username IS NULL THEN
        RAISE EXCEPTION 'Cannot clear an assigned username' USING ERRCODE = '23514';
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER mirror_legacy_account BEFORE UPDATE OF status, is_suspended, display_name, username
    ON wecan.users FOR EACH ROW EXECUTE FUNCTION wecan.mirror_legacy_account();

CREATE FUNCTION wecan.mirror_legacy_profile() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    UPDATE wecan.users SET display_name = NEW.display_name WHERE id = NEW.user_id AND issuer IS NOT NULL;
    RETURN NEW;
END $$;

CREATE TRIGGER mirror_legacy_profile AFTER UPDATE OF display_name ON wecan.user_profiles
    FOR EACH ROW EXECUTE FUNCTION wecan.mirror_legacy_profile();

-- Identity saves the account before dependent rows. Validate the final state at commit.
CREATE FUNCTION wecan.check_new_registration() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NOT EXISTS (
        SELECT FROM wecan.users u JOIN wecan.user_profiles p ON p.user_id = u.id
        WHERE u.id = NEW.id AND u.username IS NOT NULL AND u.status = 1 AND NOT u.is_suspended
          AND u.issuer IS NULL AND u.display_name IS NULL
          AND NOT EXISTS (SELECT FROM wecan.username_holds h
                          WHERE h.username = u.username AND h.release_at > statement_timestamp())
          AND p.full_name IS NOT NULL AND isfinite(p.date_of_birth)
          AND p.date_of_birth <= (transaction_timestamp() AT TIME ZONE 'UTC')::date - interval '18 years'
          AND ((u.password_hash IS NOT NULL AND length(u.password_hash) > 0
                AND (u.email_confirmed OR u.phone_number_confirmed))
               OR EXISTS (SELECT FROM wecan.user_logins l WHERE l.user_id = u.id))
    ) THEN
        RAISE EXCEPTION 'Incomplete registration' USING ERRCODE = '23514';
    END IF;

    IF EXISTS (
        SELECT FROM (VALUES ('terms', 1), ('privacy', 2)) AS required(kind, decision)
        WHERE NOT EXISTS (
            SELECT FROM wecan.user_consents c JOIN wecan.consent_documents d ON d.id = c.consent_document_id
            WHERE c.user_id = NEW.id AND d.document_type = required.kind AND c.action = required.decision
              AND d.published_at <= c.recorded_at AND c.recorded_at <= statement_timestamp()
              AND NOT EXISTS (
                  SELECT FROM wecan.consent_documents newer WHERE newer.document_type = d.document_type
                    AND newer.is_material AND newer.published_at > d.published_at
                    AND newer.published_at <= statement_timestamp()
              )
              AND NOT EXISTS (
                  SELECT FROM wecan.user_consents later WHERE later.user_id = NEW.id
                    AND later.consent_document_id = d.id AND later.recorded_at >= c.recorded_at
                    AND later.action <> c.action
              )
        )
    ) THEN
        RAISE EXCEPTION 'Missing registration consent' USING ERRCODE = '23514';
    END IF;
    RETURN NULL;
END $$;

CREATE CONSTRAINT TRIGGER check_new_registration AFTER INSERT ON wecan.users
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION wecan.check_new_registration();
COMMIT;

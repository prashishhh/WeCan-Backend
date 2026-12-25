-- Names that staff refuse, and names that a blocked person keeps seeing (decision C40, finding R18).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- name_kind: 1 display name, 2 username. A row stays after the person chose a new name, so that they cannot go back to the
-- refused one. It goes with the account.
CREATE TABLE wecan.name_requirements (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    name_kind smallint NOT NULL CHECK (name_kind IN (1, 2)),
    refused_name text NOT NULL,
    required_at timestamptz NOT NULL,
    met_at timestamptz CHECK (met_at >= required_at)
);
CREATE UNIQUE INDEX name_requirements_one_open_key ON wecan.name_requirements(user_id, name_kind) WHERE met_at IS NULL;
CREATE INDEX name_requirements_user_idx ON wecan.name_requirements(user_id, name_kind);

-- The names that somebody had when they blocked another person.
ALTER TABLE wecan.blocks ADD COLUMN blocker_display_name text, ADD COLUMN blocker_username text;
UPDATE wecan.blocks b SET blocker_display_name = p.display_name, blocker_username = u.username
FROM wecan.users u JOIN wecan.user_profiles p ON p.user_id = u.id WHERE u.id = b.blocker_id;

CREATE FUNCTION wecan.keep_names_at_block()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    SELECT p.display_name, u.username INTO NEW.blocker_display_name, NEW.blocker_username
    FROM wecan.users u JOIN wecan.user_profiles p ON p.user_id = u.id WHERE u.id = NEW.blocker_id;
    RETURN NEW;
END $$;
REVOKE ALL ON FUNCTION wecan.keep_names_at_block() FROM PUBLIC;
CREATE TRIGGER keep_names_at_block BEFORE INSERT ON wecan.blocks
    FOR EACH ROW EXECUTE FUNCTION wecan.keep_names_at_block();

-- The names of a person as the reader knew them before that person blocked the reader. No row when there is no block.
CREATE FUNCTION wecan.names_before_block(person uuid, reader uuid)
RETURNS TABLE (display_name text, username text)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT blocker_display_name, blocker_username FROM wecan.blocks WHERE blocker_id = person AND blocked_id = reader;
$$;
REVOKE ALL ON FUNCTION wecan.names_before_block(uuid, uuid) FROM PUBLIC;

-- Takes a name away and leaves a placeholder. Returns false when the person has to choose this name already. A refused
-- username is held for good, so nobody takes it. The lock is the one that every change of a username takes.
CREATE FUNCTION wecan.require_new_name(account uuid, kind smallint, moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    refused text;
    placeholder text := 'user_' || substr(replace(gen_random_uuid()::text, '-', ''), 1, 12);
BEGIN
    PERFORM FROM wecan.users WHERE id = account FOR UPDATE;
    IF EXISTS (SELECT FROM wecan.name_requirements r
               WHERE r.user_id = account AND r.name_kind = kind AND r.met_at IS NULL) THEN
        RETURN false;
    END IF;
    IF kind = 1 THEN
        SELECT p.display_name INTO STRICT refused FROM wecan.user_profiles p WHERE p.user_id = account FOR UPDATE;
        UPDATE wecan.user_profiles SET display_name = 'WeCan user' WHERE user_id = account;
        UPDATE wecan.blocks SET blocker_display_name = 'WeCan user' WHERE blocker_id = account;
    ELSE
        SELECT u.username INTO STRICT refused FROM wecan.users u WHERE u.id = account;
        PERFORM pg_advisory_xact_lock(hashtextextended('wecan:username:' || refused, 0));
        UPDATE wecan.users SET username = placeholder, normalized_username = upper(placeholder),
                               concurrency_stamp = gen_random_uuid()::text
        WHERE id = account;
        INSERT INTO wecan.username_holds (username, release_at) VALUES (refused, 'infinity')
        ON CONFLICT (username) DO UPDATE SET release_at = 'infinity';
        UPDATE wecan.blocks SET blocker_username = placeholder WHERE blocker_id = account;
    END IF;
    INSERT INTO wecan.name_requirements (id, user_id, name_kind, refused_name, required_at)
    VALUES (gen_random_uuid(), account, kind, refused, moment);
    RETURN true;
END $$;
REVOKE ALL ON FUNCTION wecan.require_new_name(uuid, smallint, timestamptz) FROM PUBLIC;

-- What the app tells the person. kind 3: a new display name is needed, 4: a new username.
ALTER TABLE wecan.account_notices
    DROP CONSTRAINT account_notices_kind_check,
    ADD CONSTRAINT account_notices_kind_check CHECK (kind BETWEEN 1 AND 4);
-- kind 48: staff refused a name of the person.
ALTER TABLE wecan.outbox_events
    DROP CONSTRAINT outbox_events_kind_check,
    ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 48);
ALTER TABLE wecan.notifications
    DROP CONSTRAINT notifications_kind_check,
    ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 48);

-- kind 27: a display name was refused, 28: a username.
ALTER TABLE wecan.staff_actions
    DROP CONSTRAINT staff_actions_kind_check,
    ADD CONSTRAINT staff_actions_kind_check CHECK (kind BETWEEN 1 AND 28),
    DROP CONSTRAINT staff_actions_person,
    ADD CONSTRAINT staff_actions_person
        CHECK ((kind BETWEEN 6 AND 11 OR kind BETWEEN 14 AND 19 OR kind BETWEEN 25 AND 28) = (subject_user_id IS NOT NULL)),
    DROP CONSTRAINT staff_actions_rule,
    ADD CONSTRAINT staff_actions_rule
        CHECK ((kind BETWEEN 7 AND 10 OR kind IN (16, 27, 28)) = (rule IS NOT NULL));

COMMIT;

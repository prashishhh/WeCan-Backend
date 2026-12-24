-- Report review and actions on accounts (step D10, part 2; Discovery requirements section 14, decisions C21, C22, C23,
-- C36 and C37).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- All open reports about one record form one case, so staff decide once. target_type is that of wecan.reports.
-- outcome: 1 no action, 2 content removed, 3 action on the account.
CREATE TABLE wecan.report_cases (
    id uuid PRIMARY KEY,
    target_type smallint NOT NULL,
    target_id uuid NOT NULL,
    subject_id uuid NOT NULL REFERENCES wecan.users ON DELETE RESTRICT,
    is_urgent boolean NOT NULL,
    opened_at timestamptz NOT NULL,
    closed_at timestamptz CHECK (closed_at >= opened_at),
    outcome smallint CHECK (outcome BETWEEN 1 AND 3),
    CHECK ((closed_at IS NULL) = (outcome IS NULL))
);
CREATE UNIQUE INDEX report_cases_one_open_key ON wecan.report_cases(target_type, target_id) WHERE closed_at IS NULL;
CREATE INDEX report_cases_waiting_idx ON wecan.report_cases(is_urgent DESC, opened_at) WHERE closed_at IS NULL;
CREATE INDEX report_cases_subject_idx ON wecan.report_cases(subject_id, opened_at DESC);

-- No report could be closed before this step, so every existing one is open. Reasons 1 (harassment) and 4 (unsafe
-- activity) are urgent.
ALTER TABLE wecan.reports ADD COLUMN case_id uuid REFERENCES wecan.report_cases ON DELETE RESTRICT;
INSERT INTO wecan.report_cases (id, target_type, target_id, subject_id, is_urgent, opened_at)
SELECT gen_random_uuid(), target_type, target_id, subject_id, bool_or(reason IN (1, 4)), min(created_at)
FROM wecan.reports WHERE status = 1
GROUP BY target_type, target_id, subject_id;
UPDATE wecan.reports r SET case_id = c.id
FROM wecan.report_cases c WHERE c.target_type = r.target_type AND c.target_id = r.target_id;
ALTER TABLE wecan.reports ALTER COLUMN case_id SET NOT NULL;
CREATE INDEX reports_case_idx ON wecan.reports(case_id, created_at);
-- The copies that are due for removal.
CREATE INDEX reports_copy_idx ON wecan.reports(closed_at) WHERE content_copy IS NOT NULL AND status = 2;

-- Puts a new report into the open case about the same record, or opens one. A report that arrives while the case is
-- being closed waits for that decision and then opens a new case.
CREATE FUNCTION wecan.join_report_case()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    INSERT INTO wecan.report_cases AS c (id, target_type, target_id, subject_id, is_urgent, opened_at)
    VALUES (gen_random_uuid(), NEW.target_type, NEW.target_id, NEW.subject_id, NEW.reason IN (1, 4), NEW.created_at)
    ON CONFLICT (target_type, target_id) WHERE closed_at IS NULL
        DO UPDATE SET is_urgent = c.is_urgent OR EXCLUDED.is_urgent
    RETURNING id INTO NEW.case_id;
    RETURN NEW;
END $$;
REVOKE ALL ON FUNCTION wecan.join_report_case() FROM PUBLIC;
CREATE TRIGGER join_report_case BEFORE INSERT ON wecan.reports
    FOR EACH ROW EXECUTE FUNCTION wecan.join_report_case();

-- Everything that waits for staff, in one list. Each later feature replaces the view and adds what it needs checked.
-- kind: 1 report case.
CREATE VIEW wecan.staff_queue AS
SELECT 1::smallint AS kind, id AS item_id, target_type, subject_id, is_urgent, opened_at AS waiting_since
FROM wecan.report_cases WHERE closed_at IS NULL;

-- Whether this member of the team may decide about this person. Nobody decides about themselves. Staff leave a
-- connection of their own account, and everybody on the team, to a manager.
CREATE FUNCTION wecan.staff_may_handle(member uuid, person uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (
        SELECT FROM wecan.staff_accounts s
        WHERE s.id = member AND s.status = 2 AND s.app_user_id IS DISTINCT FROM person
          AND (s.role = 2
               OR NOT EXISTS (SELECT FROM wecan.staff_accounts t WHERE t.app_user_id = person AND t.status <> 3)
              AND NOT EXISTS (SELECT FROM wecan.connections c
                              WHERE c.status = 2 AND c.low_id = least(s.app_user_id, person)
                                AND c.high_id = greatest(s.app_user_id, person))))
$$;
REVOKE ALL ON FUNCTION wecan.staff_may_handle(uuid, uuid) FROM PUBLIC;

-- Suspensions and bans. kind: 1 suspension, 2 ban. rule is the broken rule, with the numbers of wecan.reports.reason.
-- Rows stay after they end and after the account is deleted, because deleting an account does not undo a restriction.
CREATE TABLE wecan.account_restrictions (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE RESTRICT,
    kind smallint NOT NULL CHECK (kind BETWEEN 1 AND 2),
    rule smallint NOT NULL CHECK (rule BETWEEN 1 AND 5),
    started_at timestamptz NOT NULL,
    ends_at timestamptz CHECK (ends_at > started_at),
    ended_at timestamptz CHECK (ended_at >= started_at),
    CHECK ((kind = 1) = (ends_at IS NOT NULL))
);
CREATE UNIQUE INDEX account_restrictions_one_open_key ON wecan.account_restrictions(user_id) WHERE ended_at IS NULL;
CREATE INDEX account_restrictions_due_idx ON wecan.account_restrictions(ends_at) WHERE ended_at IS NULL;

-- An account under a restriction never becomes active: keeping it after a deletion request, or reactivating it, leads to
-- suspended or banned instead. The name sorts before mirror_legacy_account, which copies the final status.
CREATE FUNCTION wecan.apply_account_restriction()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    restriction smallint;
BEGIN
    SELECT kind INTO restriction FROM wecan.account_restrictions WHERE user_id = NEW.id AND ended_at IS NULL;
    IF FOUND THEN
        NEW.status := CASE restriction WHEN 1 THEN 2 ELSE 6 END;
    END IF;
    RETURN NEW;
END $$;
REVOKE ALL ON FUNCTION wecan.apply_account_restriction() FROM PUBLIC;
CREATE TRIGGER apply_account_restriction BEFORE UPDATE OF status ON wecan.users
    FOR EACH ROW WHEN (NEW.status = 1) EXECUTE FUNCTION wecan.apply_account_restriction();

-- What the app tells a person about a decision of staff. kind: 1 warning, 2 content removed. target_type names the kind
-- of record that was removed.
CREATE TABLE wecan.account_notices (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    kind smallint NOT NULL CHECK (kind BETWEEN 1 AND 2),
    rule smallint NOT NULL CHECK (rule BETWEEN 1 AND 5),
    target_type smallint,
    created_at timestamptz NOT NULL,
    CHECK ((kind = 2) = (target_type IS NOT NULL))
);
CREATE INDEX account_notices_user_idx ON wecan.account_notices(user_id, created_at DESC);

-- kind 4: a report was reviewed, 5: a warning, 6: content of the person was removed.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 6);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 6);

-- Decisions about people, content and the banned words join the record of staff actions. kind: 6 report dismissed,
-- 7 content removed, 8 warned, 9 suspended, 10 banned, 11 restriction lifted, 12 banned word added, 13 banned word
-- removed.
ALTER TABLE wecan.staff_actions
    ADD COLUMN subject_user_id uuid REFERENCES wecan.users ON DELETE RESTRICT,
    ADD COLUMN case_id uuid REFERENCES wecan.report_cases ON DELETE RESTRICT,
    ADD COLUMN rule smallint CHECK (rule BETWEEN 1 AND 5),
    ADD COLUMN ends_at timestamptz,
    ADD COLUMN word text CHECK (length(word) <= 60),
    DROP CONSTRAINT staff_actions_kind_check,
    ADD CONSTRAINT staff_actions_kind_check CHECK (kind BETWEEN 1 AND 13),
    ADD CONSTRAINT staff_actions_person CHECK ((kind BETWEEN 6 AND 11) = (subject_user_id IS NOT NULL)),
    ADD CONSTRAINT staff_actions_case CHECK (kind NOT IN (6, 7) OR case_id IS NOT NULL),
    ADD CONSTRAINT staff_actions_rule CHECK ((kind BETWEEN 7 AND 10) = (rule IS NOT NULL)),
    ADD CONSTRAINT staff_actions_end CHECK ((kind = 9) = (ends_at IS NOT NULL)),
    ADD CONSTRAINT staff_actions_word CHECK ((kind BETWEEN 12 AND 13) = (word IS NOT NULL)),
    ADD CONSTRAINT staff_actions_decision CHECK (kind < 6 OR reason IS NOT NULL);
CREATE INDEX staff_actions_person_idx ON wecan.staff_actions(subject_user_id, created_at DESC)
    WHERE subject_user_id IS NOT NULL;
CREATE INDEX staff_actions_newest_idx ON wecan.staff_actions(created_at DESC, id DESC);

-- Removes what a case is about. Each later feature replaces the function and adds its own kind of record.
-- 1 profile: the bio is emptied and the profile hidden, until the person writes a new one and shows it again.
-- 2 connection request: the introduction is emptied. 3 message: it stays in the chat as a deleted message.
CREATE FUNCTION wecan.remove_reported_content(target_type smallint, target_id uuid, removed_at timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    chat uuid;
BEGIN
    CASE target_type
    WHEN 1 THEN
        UPDATE wecan.discovery_profiles
        SET bio = NULL, visible_since = NULL, consent_document_id = NULL, updated_at = greatest(updated_at, removed_at)
        WHERE user_id = target_id;
    WHEN 2 THEN
        UPDATE wecan.connections SET introduction = NULL WHERE id = target_id;
    WHEN 3 THEN
        UPDATE wecan.messages SET sender_id = NULL, text = NULL, client_message_id = NULL WHERE id = target_id
        RETURNING conversation_id INTO chat;
        IF chat IS NOT NULL THEN
            PERFORM wecan.signal_live('conversation', chat, (SELECT array_agg(user_id) FROM wecan.conversation_members
                                                             WHERE conversation_id = chat AND left_at IS NULL));
        END IF;
    END CASE;
END $$;
REVOKE ALL ON FUNCTION wecan.remove_reported_content(smallint, uuid, timestamptz) FROM PUBLIC;

COMMIT;

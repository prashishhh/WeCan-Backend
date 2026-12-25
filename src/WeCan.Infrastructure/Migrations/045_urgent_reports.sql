-- Reports that cannot wait (decision C43): new reasons, how soon a person looks, alerts for the team, the record of who
-- opened a case, and photos that stay for staff when the reported person deletes the account (decision C27).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- reason 7: a person under 18, 8: self-harm or suicide, 9: exploitation or abuse of children, 10: a credible threat or
-- immediate danger.
ALTER TABLE wecan.reports
    DROP CONSTRAINT reports_reason_check,
    ADD CONSTRAINT reports_reason_check CHECK (reason BETWEEN 1 AND 10);

-- Somebody who learns more can report the same thing again for another reason while the first report is open. Both are
-- in the same case.
CREATE UNIQUE INDEX reports_open_reason_key ON wecan.reports(reporter_id, target_type, target_id, reason)
    WHERE status = 1;
DROP INDEX wecan.reports_one_open_key;

-- A broken rule has the number of its reason. Wrong details of a place (6) and self-harm (8) are not rules that a person
-- breaks.
ALTER TABLE wecan.staff_actions
    DROP CONSTRAINT staff_actions_rule_check,
    ADD CONSTRAINT staff_actions_rule_check CHECK (rule IN (1, 2, 3, 4, 5, 7, 9, 10));
ALTER TABLE wecan.account_restrictions
    DROP CONSTRAINT account_restrictions_rule_check,
    ADD CONSTRAINT account_restrictions_rule_check CHECK (rule IN (1, 2, 3, 4, 5, 7, 9, 10));
ALTER TABLE wecan.account_notices
    DROP CONSTRAINT account_notices_rule_check,
    ADD CONSTRAINT account_notices_rule_check CHECK (rule IN (1, 2, 3, 4, 5, 7, 9, 10));

-- urgent_since: since when the case is urgent, which can be later than its first report. is_critical: somebody may be in
-- danger now, so managers are told at once. first_opened_at: when a member of the team first looked at it as it is now.
-- alerted_at and overdue_alerted_at: when the team was told that it arrived, and that it waits too long.
ALTER TABLE wecan.report_cases
    ADD COLUMN is_critical boolean NOT NULL DEFAULT false,
    ADD COLUMN urgent_since timestamptz,
    ADD COLUMN first_opened_at timestamptz,
    ADD COLUMN alerted_at timestamptz,
    ADD COLUMN overdue_alerted_at timestamptz;
UPDATE wecan.report_cases SET urgent_since = opened_at WHERE is_urgent;
ALTER TABLE wecan.report_cases
    ADD CONSTRAINT report_cases_urgent CHECK (is_urgent = (urgent_since IS NOT NULL)),
    ADD CONSTRAINT report_cases_critical CHECK (is_urgent OR NOT is_critical);
-- A case is about one person as well as one record: when a community has a new owner, reports about the time after that
-- do not join a case about the earlier one.
CREATE UNIQUE INDEX report_cases_one_open_person_key
    ON wecan.report_cases(target_type, target_id, subject_id) NULLS NOT DISTINCT WHERE closed_at IS NULL;
DROP INDEX wecan.report_cases_one_open_key;
DROP INDEX wecan.report_cases_waiting_idx;
CREATE INDEX report_cases_waiting_idx ON wecan.report_cases(is_critical DESC, is_urgent DESC, opened_at)
    WHERE closed_at IS NULL;

-- Puts a new report into the open case about the same record and person, or opens one. A report that is more serious than
-- the case makes the case more serious, and the team is told again.
CREATE OR REPLACE FUNCTION wecan.join_report_case()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    critical boolean := NEW.reason IN (8, 9, 10);
    urgent boolean := critical OR NEW.reason IN (1, 4, 7);
BEGIN
    INSERT INTO wecan.report_cases AS c (id, target_type, target_id, subject_id, is_urgent, is_critical, urgent_since,
                                         opened_at)
    VALUES (gen_random_uuid(), NEW.target_type, NEW.target_id, NEW.subject_id, urgent, critical,
            CASE WHEN urgent THEN NEW.created_at END, NEW.created_at)
    ON CONFLICT (target_type, target_id, subject_id) WHERE closed_at IS NULL
        DO UPDATE SET is_urgent = c.is_urgent OR EXCLUDED.is_urgent,
                      is_critical = c.is_critical OR EXCLUDED.is_critical,
                      urgent_since = coalesce(c.urgent_since, EXCLUDED.urgent_since)
    RETURNING id INTO NEW.case_id;
    RETURN NEW;
END $$;

CREATE FUNCTION wecan.raise_report_case()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    NEW.first_opened_at := NULL;
    NEW.alerted_at := NULL;
    NEW.overdue_alerted_at := NULL;
    RETURN NEW;
END $$;
REVOKE ALL ON FUNCTION wecan.raise_report_case() FROM PUBLIC;
CREATE TRIGGER raise_report_case BEFORE UPDATE OF is_urgent, is_critical ON wecan.report_cases
    FOR EACH ROW WHEN (NEW.is_urgent AND NOT OLD.is_urgent OR NEW.is_critical AND NOT OLD.is_critical)
    EXECUTE FUNCTION wecan.raise_report_case();

-- The two last columns are new. The rest is as before.
CREATE OR REPLACE VIEW wecan.staff_queue AS
SELECT 1::smallint AS kind, id AS item_id, target_type, subject_id, is_urgent, opened_at AS waiting_since, is_critical,
       urgent_since
FROM wecan.report_cases WHERE closed_at IS NULL AND target_type <> 12
UNION ALL
SELECT 2::smallint, m.id, NULL::smallint, m.owner_id, false, m.uploaded_at, false, NULL::timestamptz
FROM wecan.media_files m JOIN wecan.users u ON u.id = m.owner_id AND u.status = 1
WHERE m.state = 1
UNION ALL
SELECT 3::smallint, k.id, k.target_type, k.owner_id, false, k.sent_at, false, NULL::timestamptz
FROM wecan.content_checks k JOIN wecan.users u ON u.id = k.owner_id AND u.status = 1
WHERE k.decided_at IS NULL
UNION ALL
SELECT 4::smallint, c.id, 8::smallint, c.former_owner_id, false, c.read_only_at, false, NULL::timestamptz
FROM wecan.communities c WHERE c.state = 4
UNION ALL
SELECT 5::smallint, w.place_id, 12::smallint, NULL::uuid, bool_or(w.is_urgent), min(w.since), bool_or(w.is_critical),
       min(w.urgent_since)
FROM (SELECT target_id AS place_id, is_urgent, opened_at AS since, is_critical, urgent_since
      FROM wecan.report_cases WHERE closed_at IS NULL AND target_type = 12
      UNION ALL
      SELECT place_id, false, news_since, false, NULL FROM wecan.place_corrections WHERE news_since IS NOT NULL
      UNION ALL
      SELECT e.place_id, false, e.missing_since, false, NULL
      FROM wecan.place_source_entries e JOIN wecan.places p ON p.id = e.place_id AND p.state = 3
      WHERE e.missing_since IS NOT NULL
        AND (EXISTS (SELECT FROM wecan.place_corrections c WHERE c.place_id = e.place_id)
             OR EXISTS (SELECT FROM wecan.saved_items s WHERE s.item_type = 4 AND s.item_id = e.place_id)
             OR EXISTS (SELECT FROM wecan.activities a WHERE a.place_id = e.place_id AND a.state = 2)
             OR EXISTS (SELECT FROM wecan.events v WHERE v.place_id = e.place_id AND v.state IN (2, 3)))) w
GROUP BY w.place_id;

-- Whom to tell by email that urgent cases arrived or that cases wait too long, with counts only. Everybody on the team
-- who may handle a case hears of a new urgent one, and managers hear of what is late. The cases are marked in the
-- caller's transaction, so an email that cannot be sent is tried again. A case that nobody can be told about yet stays
-- unmarked too. One server does this at a time.
CREATE FUNCTION wecan.claim_staff_alerts(moment timestamptz, critical_after interval, urgent_after interval,
                                         ordinary_after interval)
RETURNS TABLE (email varchar, critical integer, urgent integer, overdue integer)
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    arrived uuid[];
    late uuid[];
BEGIN
    IF NOT pg_try_advisory_xact_lock(hashtextextended('wecan.staff_alerts', 0)) THEN
        RETURN;
    END IF;
    WITH told AS (
        UPDATE wecan.report_cases c SET alerted_at = moment
        WHERE c.closed_at IS NULL AND c.is_urgent AND c.alerted_at IS NULL
          AND EXISTS (SELECT FROM wecan.staff_accounts s WHERE s.status = 2 AND wecan.staff_may_handle(s.id, c.subject_id))
        RETURNING c.id
    )
    SELECT coalesce(array_agg(id), '{}') INTO arrived FROM told;
    -- An urgent case waits for a look, and any other for a decision.
    WITH told AS (
        UPDATE wecan.report_cases c SET overdue_alerted_at = moment
        WHERE c.closed_at IS NULL AND c.overdue_alerted_at IS NULL
          AND CASE WHEN c.is_urgent
                   THEN c.first_opened_at IS NULL
                        AND c.alerted_at + CASE WHEN c.is_critical THEN critical_after ELSE urgent_after END <= moment
                   ELSE c.opened_at + ordinary_after <= moment END
          AND EXISTS (SELECT FROM wecan.staff_accounts s
                      WHERE s.status = 2 AND s.role = 2 AND wecan.staff_may_handle(s.id, c.subject_id))
        RETURNING c.id
    )
    SELECT coalesce(array_agg(id), '{}') INTO late FROM told;
    RETURN QUERY
    SELECT s.email, count(*) FILTER (WHERE c.is_critical AND c.id = ANY(arrived))::integer,
           count(*) FILTER (WHERE NOT c.is_critical AND c.id = ANY(arrived))::integer,
           count(*) FILTER (WHERE s.role = 2 AND c.id = ANY(late))::integer
    FROM wecan.staff_accounts s JOIN wecan.report_cases c ON c.id = ANY(arrived || late)
    WHERE s.status = 2 AND wecan.staff_may_handle(s.id, c.subject_id) AND (c.id = ANY(arrived) OR s.role = 2)
    GROUP BY s.id, s.email;
END $$;
REVOKE ALL ON FUNCTION wecan.claim_staff_alerts(timestamptz, interval, interval, interval) FROM PUBLIC;

-- kind 25: a member of the team opened a case, 26: opened an account. Reading what people reported is recorded like a
-- decision, without a reason.
ALTER TABLE wecan.staff_actions
    DROP CONSTRAINT staff_actions_kind_check,
    ADD CONSTRAINT staff_actions_kind_check CHECK (kind BETWEEN 1 AND 26),
    DROP CONSTRAINT staff_actions_person,
    ADD CONSTRAINT staff_actions_person
        CHECK ((kind BETWEEN 6 AND 11 OR kind BETWEEN 14 AND 19 OR kind IN (25, 26)) = (subject_user_id IS NOT NULL)),
    DROP CONSTRAINT staff_actions_case,
    ADD CONSTRAINT staff_actions_case CHECK (kind NOT IN (6, 7, 25) OR case_id IS NOT NULL),
    DROP CONSTRAINT staff_actions_decision,
    ADD CONSTRAINT staff_actions_decision
        CHECK (kind < 6 OR kind IN (14, 15, 17, 20, 21, 22, 24, 25, 26) OR reason IS NOT NULL);

-- Takes away every picture of an account that is being deleted. One that a report still shows stays for staff alone, like
-- the copied text and no longer. The regular tidying removes it afterwards.
CREATE FUNCTION wecan.forget_photos(account uuid, moment timestamptz)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    UPDATE wecan.media_files
    SET state = 4, position = NULL, replaces_id = NULL, refusal = NULL, removed_at = greatest(moment, uploaded_at)
    WHERE owner_id = account AND state <> 4 AND wecan.is_reported_photo(id, owner_id);
    DELETE FROM wecan.media_files WHERE owner_id = account AND NOT wecan.is_reported_photo(id, owner_id);
$$;
REVOKE ALL ON FUNCTION wecan.forget_photos(uuid, timestamptz) FROM PUBLIC;

COMMIT;

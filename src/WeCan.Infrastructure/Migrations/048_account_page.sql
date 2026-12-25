-- Suspended and banned people: what they are told, how they appeal, and how they delete their account (corrections of
-- Module 2, step 5, findings R8 and R9, decision C42).
--
-- They cannot sign in to the app, so all of it happens on a web page. A visit starts after the person proved who they
-- are, and never gives access to the app.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- What a person may do on the account page after they proved who they are. Single use and short, like the choices of the
-- sign-in page. Only a hash of the random token is stored, with the security stamp when a password was accepted.
CREATE TABLE wecan.account_page_visits (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    token_hash bytea NOT NULL UNIQUE CHECK (length(token_hash) = 32),
    credential_stamp text,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL
        CHECK (expires_at > created_at AND expires_at <= created_at + interval '15 minutes'),
    used_at timestamptz CHECK (used_at >= created_at)
);
CREATE INDEX account_page_visits_expiry_idx ON wecan.account_page_visits(expires_at);
CREATE INDEX account_page_visits_user_idx ON wecan.account_page_visits(user_id);

-- One appeal for each suspension or ban. The text is emptied twelve months after the decision, and the row goes with the
-- account. The decision itself stays in the record of staff actions.
CREATE TABLE wecan.appeals (
    id uuid PRIMARY KEY,
    restriction_id uuid NOT NULL UNIQUE REFERENCES wecan.account_restrictions ON DELETE CASCADE,
    user_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    text varchar(1000) CHECK (text <> ''),
    sent_at timestamptz NOT NULL,
    decided_at timestamptz CHECK (decided_at >= sent_at),
    accepted boolean,
    CHECK ((decided_at IS NULL) = (accepted IS NULL)),
    CHECK (decided_at IS NOT NULL OR text IS NOT NULL)
);
CREATE INDEX appeals_waiting_idx ON wecan.appeals(sent_at) WHERE decided_at IS NULL;
CREATE INDEX appeals_user_idx ON wecan.appeals(user_id);

-- The suspension or ban of one account, for the account page. The roles that serve people cannot read restrictions, so
-- this answers only for the account that proved itself, and leaves out who decided and why. appeal: 0 none, 1 waiting,
-- 2 refused.
CREATE FUNCTION wecan.restriction_in_force(person uuid)
RETURNS TABLE (kind smallint, rule smallint, started_at timestamptz, ends_at timestamptz, appeal smallint)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT r.kind, r.rule, r.started_at, r.ends_at,
           (CASE WHEN a.id IS NULL THEN 0 WHEN a.decided_at IS NULL THEN 1 ELSE 2 END)::smallint
    FROM wecan.account_restrictions r LEFT JOIN wecan.appeals a ON a.restriction_id = r.id
    WHERE r.user_id = person AND r.ended_at IS NULL
$$;
REVOKE ALL ON FUNCTION wecan.restriction_in_force(uuid) FROM PUBLIC;

-- Saves an appeal against the restriction in force. Returns false when there is none, or it was appealed already.
CREATE FUNCTION wecan.send_appeal(appeal uuid, person uuid, words text, moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    INSERT INTO wecan.appeals (id, restriction_id, user_id, text, sent_at)
    SELECT appeal, r.id, r.user_id, words, moment
    FROM wecan.account_restrictions r WHERE r.user_id = person AND r.ended_at IS NULL
    ON CONFLICT (restriction_id) DO NOTHING;
    RETURN FOUND;
END $$;
REVOKE ALL ON FUNCTION wecan.send_appeal(uuid, uuid, text, timestamptz) FROM PUBLIC;

-- kind 6 joins the waiting list: an appeal against a restriction that is still in force.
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
GROUP BY w.place_id
UNION ALL
SELECT 6::smallint, a.id, NULL::smallint, a.user_id, false, a.sent_at, false, NULL::timestamptz
FROM wecan.appeals a JOIN wecan.account_restrictions r ON r.id = a.restriction_id AND r.ended_at IS NULL
WHERE a.decided_at IS NULL;

-- kind: 29 an appeal was accepted, 30 it was refused.
ALTER TABLE wecan.staff_actions
    DROP CONSTRAINT staff_actions_kind_check,
    ADD CONSTRAINT staff_actions_kind_check CHECK (kind BETWEEN 1 AND 30),
    DROP CONSTRAINT staff_actions_person,
    ADD CONSTRAINT staff_actions_person
        CHECK ((kind BETWEEN 6 AND 11 OR kind BETWEEN 14 AND 19 OR kind BETWEEN 25 AND 30) = (subject_user_id IS NOT NULL));

COMMIT;

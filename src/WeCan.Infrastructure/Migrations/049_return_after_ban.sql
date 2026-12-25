-- Coming back after a ban, and how long old records are kept (corrections of Module 2, step 6, findings R7 and R20,
-- decision C41).
--
-- When the deletion of a banned account completes, a keyed code of each verified contact is kept for a limited time. A
-- code cannot be turned back into a contact, and the key is outside the database. Nothing here describes a device.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- One row for each ban whose account is gone. The hourly tidying removes it, and everything below it, when it expires.
CREATE TABLE wecan.ban_records (
    restriction_id uuid PRIMARY KEY REFERENCES wecan.account_restrictions ON DELETE CASCADE,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL CHECK (expires_at > created_at)
);
CREATE INDEX ban_records_expiry_idx ON wecan.ban_records(expires_at);

-- kind: 1 Google, 2 Apple, 3 email address, 4 phone number.
CREATE TABLE wecan.ban_identifiers (
    restriction_id uuid NOT NULL REFERENCES wecan.ban_records ON DELETE CASCADE,
    kind smallint NOT NULL CHECK (kind BETWEEN 1 AND 4),
    identifier_code bytea NOT NULL CHECK (length(identifier_code) = 32),
    PRIMARY KEY (restriction_id, kind, identifier_code)
);
CREATE INDEX ban_identifiers_code_idx ON wecan.ban_identifiers(identifier_code, kind);

-- What a manager looks at. Without user_id: somebody could not sign up and asks why. With user_id: an account was opened
-- with a phone number of a banned person, which never stops anybody. answer: 1 somebody else, 2 the match stays. Ending
-- the ban removes the row.
CREATE TABLE wecan.sign_up_reviews (
    id uuid PRIMARY KEY,
    restriction_id uuid NOT NULL REFERENCES wecan.ban_records ON DELETE CASCADE,
    user_id uuid REFERENCES wecan.users ON DELETE CASCADE,
    matched smallint[] NOT NULL CHECK (cardinality(matched) BETWEEN 1 AND 4),
    explanation varchar(1000) CHECK (explanation <> ''),
    sent_at timestamptz NOT NULL,
    decided_at timestamptz CHECK (decided_at >= sent_at),
    answer smallint CHECK (answer BETWEEN 1 AND 2),
    CHECK ((decided_at IS NULL) = (answer IS NULL)),
    CHECK (user_id IS NULL OR (explanation IS NULL AND matched = ARRAY[4::smallint])),
    CHECK (user_id IS NOT NULL OR decided_at IS NOT NULL OR explanation IS NOT NULL)
);
CREATE UNIQUE INDEX sign_up_reviews_one_waiting_key ON wecan.sign_up_reviews(restriction_id)
    WHERE user_id IS NULL AND decided_at IS NULL;
CREATE UNIQUE INDEX sign_up_reviews_account_key ON wecan.sign_up_reviews(user_id, restriction_id) WHERE user_id IS NOT NULL;
CREATE INDEX sign_up_reviews_ban_idx ON wecan.sign_up_reviews(restriction_id, decided_at);

-- Whichever way a ban ends, its codes go with it.
CREATE FUNCTION wecan.forget_ended_ban()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    DELETE FROM wecan.ban_records WHERE restriction_id = NEW.id;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.forget_ended_ban() FROM PUBLIC;
CREATE TRIGGER forget_ended_ban AFTER UPDATE OF ended_at ON wecan.account_restrictions
    FOR EACH ROW WHEN (NEW.ended_at IS NOT NULL) EXECUTE FUNCTION wecan.forget_ended_ban();

-- The verified contacts of a banned account, for the job that deletes it. Empty for everybody else, so that job cannot
-- read the contacts of other people. The email address has its lookup form.
CREATE FUNCTION wecan.contacts_of_banned(person uuid)
RETURNS TABLE (kind smallint, contact text)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT c.kind, c.contact
    FROM (SELECT (CASE l.login_provider WHEN 'Google' THEN 1 WHEN 'Apple' THEN 2 END)::smallint AS kind,
                 l.provider_key::text AS contact
          FROM wecan.user_logins l WHERE l.user_id = person AND l.login_provider IN ('Google', 'Apple')
          UNION ALL
          SELECT 3::smallint, u.normalized_email::text FROM wecan.users u WHERE u.id = person AND u.email_confirmed
          UNION ALL
          SELECT 4::smallint, u.phone_number::text FROM wecan.users u WHERE u.id = person AND u.phone_number_confirmed) c
    WHERE c.contact IS NOT NULL
      AND EXISTS (SELECT FROM wecan.account_restrictions r
                  WHERE r.user_id = person AND r.kind = 2 AND r.ended_at IS NULL)
$$;
REVOKE ALL ON FUNCTION wecan.contacts_of_banned(uuid) FROM PUBLIC;

-- Keeps the codes of a banned account until a time.
CREATE FUNCTION wecan.keep_ban_codes(person uuid, kinds smallint[], codes bytea[], moment timestamptz, until timestamptz)
RETURNS void
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    ban uuid;
BEGIN
    SELECT id INTO ban FROM wecan.account_restrictions WHERE user_id = person AND kind = 2 AND ended_at IS NULL;
    IF ban IS NULL OR coalesce(cardinality(codes), 0) = 0 THEN
        RETURN;
    END IF;
    INSERT INTO wecan.ban_records (restriction_id, created_at, expires_at) VALUES (ban, moment, until);
    INSERT INTO wecan.ban_identifiers (restriction_id, kind, identifier_code)
    SELECT ban, g.kind, g.code FROM unnest(kinds, codes) AS g(kind, code);
END $$;
REVOKE ALL ON FUNCTION wecan.keep_ban_codes(uuid, smallint[], bytea[], timestamptz, timestamptz) FROM PUBLIC;

-- The ban that the codes of a new sign-up belong to, if any: a match of more than a phone number first, then the newest.
-- review: 0 nobody asked for a review, 1 one waits, 2 one was refused after refused_since.
CREATE FUNCTION wecan.ban_match(kinds smallint[], codes bytea[], moment timestamptz, refused_since timestamptz)
RETURNS TABLE (ban uuid, matched smallint[], review smallint)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT m.restriction_id, m.matched,
           (CASE WHEN EXISTS (SELECT FROM wecan.sign_up_reviews v
                              WHERE v.restriction_id = m.restriction_id AND v.user_id IS NULL AND v.decided_at IS NULL) THEN 1
                 WHEN EXISTS (SELECT FROM wecan.sign_up_reviews v
                              WHERE v.restriction_id = m.restriction_id AND v.user_id IS NULL AND v.answer = 2
                                AND v.decided_at > refused_since) THEN 2
                 ELSE 0 END)::smallint
    FROM (SELECT i.restriction_id, array_agg(DISTINCT i.kind ORDER BY i.kind) AS matched, max(r.started_at) AS started_at
          FROM unnest(kinds, codes) AS g(kind, code)
          JOIN wecan.ban_identifiers i ON i.identifier_code = g.code AND i.kind = g.kind
          JOIN wecan.ban_records b ON b.restriction_id = i.restriction_id AND b.expires_at > moment
          JOIN wecan.account_restrictions r ON r.id = i.restriction_id AND r.ended_at IS NULL
          GROUP BY i.restriction_id) m
    ORDER BY m.matched = ARRAY[4::smallint], m.started_at DESC, m.restriction_id LIMIT 1
$$;
REVOKE ALL ON FUNCTION wecan.ban_match(smallint[], bytea[], timestamptz, timestamptz) FROM PUBLIC;

-- Asks for a review of a sign-up that a ban stopped. Returns 0 when nothing stops it, 1 when a review waits now, and 2
-- when one was refused a short time ago.
CREATE FUNCTION wecan.ask_sign_up_review(review uuid, kinds smallint[], codes bytea[], words text, moment timestamptz,
                                         refused_since timestamptz)
RETURNS smallint
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    found_match record;
BEGIN
    SELECT * INTO found_match FROM wecan.ban_match(kinds, codes, moment, refused_since);
    IF NOT FOUND OR found_match.matched = ARRAY[4::smallint] THEN
        RETURN 0;
    END IF;
    IF found_match.review <> 0 THEN
        RETURN found_match.review;
    END IF;
    INSERT INTO wecan.sign_up_reviews (id, restriction_id, matched, explanation, sent_at)
    VALUES (review, found_match.ban, found_match.matched, words, moment)
    ON CONFLICT DO NOTHING;
    RETURN 1;
END $$;
REVOKE ALL ON FUNCTION wecan.ask_sign_up_review(uuid, smallint[], bytea[], text, timestamptz, timestamptz) FROM PUBLIC;

-- Tells staff that an account was opened with a phone number of a banned person. It changes nothing for the account.
CREATE FUNCTION wecan.note_banned_number(review uuid, ban uuid, person uuid, moment timestamptz)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    INSERT INTO wecan.sign_up_reviews (id, restriction_id, user_id, matched, sent_at)
    VALUES (review, ban, person, ARRAY[4::smallint], moment)
    ON CONFLICT DO NOTHING
$$;
REVOKE ALL ON FUNCTION wecan.note_banned_number(uuid, uuid, uuid, timestamptz) FROM PUBLIC;

-- Removes reports and restrictions that ended before a time (finding R20). An open report, a restriction in force and a
-- ban whose codes are still kept always stay. The record of staff actions stays too: nobody can change it.
CREATE FUNCTION wecan.forget_old_records(before timestamptz)
RETURNS integer
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    reports_gone integer;
    restrictions_gone integer;
BEGIN
    DELETE FROM wecan.reports WHERE status = 2 AND closed_at < before;
    GET DIAGNOSTICS reports_gone = ROW_COUNT;
    DELETE FROM wecan.account_restrictions r USING wecan.users u
    WHERE u.id = r.user_id AND (r.ended_at < before OR (u.status = 5 AND u.deleted_at < before))
      AND NOT EXISTS (SELECT FROM wecan.ban_records b WHERE b.restriction_id = r.id);
    GET DIAGNOSTICS restrictions_gone = ROW_COUNT;
    RETURN reports_gone + restrictions_gone;
END $$;
REVOKE ALL ON FUNCTION wecan.forget_old_records(timestamptz) FROM PUBLIC;
CREATE INDEX reports_closed_idx ON wecan.reports(closed_at) WHERE status = 2;

-- kind 7 joins the waiting list: a sign-up that a ban stopped, or an account with a banned person's number.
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
WHERE a.decided_at IS NULL
UNION ALL
SELECT 7::smallint, v.id, NULL::smallint, r.user_id, false, v.sent_at, false, NULL::timestamptz
FROM wecan.sign_up_reviews v JOIN wecan.account_restrictions r ON r.id = v.restriction_id
WHERE v.decided_at IS NULL;

-- kind: 31 a match with a ban was somebody else, 32 the match stays.
ALTER TABLE wecan.staff_actions
    DROP CONSTRAINT staff_actions_kind_check,
    ADD CONSTRAINT staff_actions_kind_check CHECK (kind BETWEEN 1 AND 32),
    DROP CONSTRAINT staff_actions_person,
    ADD CONSTRAINT staff_actions_person
        CHECK ((kind BETWEEN 6 AND 11 OR kind BETWEEN 14 AND 19 OR kind BETWEEN 25 AND 32) = (subject_user_id IS NOT NULL));

COMMIT;

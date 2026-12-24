-- Safety (step D2, Discovery requirements section 14): blocks, reports, the banned word list, and the one rule for who
-- may see and contact whom, which every Discovery feature uses.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- One row per person and blocked person. A block works in both directions, so every check looks at both orders.
CREATE TABLE wecan.blocks (
    blocker_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    blocked_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (blocker_id, blocked_id),
    CHECK (blocker_id <> blocked_id)
);
CREATE INDEX blocks_blocked_idx ON wecan.blocks(blocked_id, blocker_id);
CREATE INDEX blocks_list_idx ON wecan.blocks(blocker_id, created_at DESC, blocked_id DESC);

-- target_type: 1 profile, whose target_id is the account. Later features add their own types.
-- reason: 1 harassment, 2 impersonation, 3 scam, 4 unsafe activity, 5 objectionable content, 6 incorrect place data.
-- status: 1 open, 2 closed. subject_id is the person responsible for what was reported.
--
-- content_copy holds the reported text as it was, so a later edit or deletion cannot remove the evidence. Accounts are
-- emptied at deletion and never removed, so both references keep working and then lead to nobody.
CREATE TABLE wecan.reports (
    id uuid PRIMARY KEY,
    reporter_id uuid NOT NULL REFERENCES wecan.users ON DELETE RESTRICT,
    target_type smallint NOT NULL CHECK (target_type = 1),
    target_id uuid NOT NULL,
    subject_id uuid NOT NULL REFERENCES wecan.users ON DELETE RESTRICT,
    reason smallint NOT NULL CHECK (reason BETWEEN 1 AND 6),
    note text CHECK (note ~ '[^[:space:]]' AND length(note) <= 500),
    content_copy jsonb CHECK (jsonb_typeof(content_copy) = 'object'),
    status smallint NOT NULL DEFAULT 1 CHECK (status BETWEEN 1 AND 2),
    created_at timestamptz NOT NULL,
    closed_at timestamptz CHECK (closed_at >= created_at),
    CHECK (reporter_id <> subject_id),
    CHECK (target_type <> 1 OR (target_id = subject_id AND reason <> 6)),
    CHECK ((status = 2) = (closed_at IS NOT NULL)),
    CHECK (status = 2 OR content_copy IS NOT NULL)
);
CREATE UNIQUE INDEX reports_one_open_key ON wecan.reports(reporter_id, target_type, target_id) WHERE status = 1;
CREATE INDEX reports_reporter_idx ON wecan.reports(reporter_id, created_at);
CREATE INDEX reports_open_idx ON wecan.reports(target_type, target_id, created_at) WHERE status = 1;
CREATE INDEX reports_subject_idx ON wecan.reports(subject_id);

-- Words and phrases refused in public texts (decision C23). The API compares them in one common form, so one entry
-- covers every letter case and spacing.
CREATE TABLE wecan.banned_words (
    word text NOT NULL CHECK (word = lower(btrim(word)) AND word ~ '[^[:space:]]' AND length(word) <= 60),
    language char(2) NOT NULL CHECK (language IN ('en', 'ne')),
    is_active boolean NOT NULL DEFAULT true,
    PRIMARY KEY (word, language)
);

-- Makes changes between the same two people take turns until the caller's transaction ends: a block, a request and an
-- acceptance. The two identifiers are ordered, so both sides take the same lock.
CREATE FUNCTION wecan.lock_pair(one uuid, other uuid)
RETURNS void
LANGUAGE sql VOLATILE
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT pg_advisory_xact_lock(hashtextextended(
        'pair:' || least(one, other)::text || ':' || greatest(one, other)::text, 0))
$$;
REVOKE ALL ON FUNCTION wecan.lock_pair(uuid, uuid) FROM PUBLIC;

-- Whether two people may deal with each other: both may use Discovery, and neither blocked the other. Shared plans and
-- groups use this. Callers learn only yes or no, never who blocked whom or why an account is refused.
CREATE FUNCTION wecan.may_interact(viewer uuid, target uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT viewer <> target
       AND NOT EXISTS (SELECT FROM wecan.blocks b
                       WHERE (b.blocker_id = viewer AND b.blocked_id = target)
                          OR (b.blocker_id = target AND b.blocked_id = viewer))
       AND wecan.can_use_discovery(viewer) AND wecan.can_use_discovery(target)
$$;
REVOKE ALL ON FUNCTION wecan.may_interact(uuid, uuid) FROM PUBLIC;

-- Whether the viewer may find the target in People and NOW: as above, and the target chose to appear. The viewer may be
-- hidden (decision C13).
CREATE FUNCTION wecan.can_discover(viewer uuid, target uuid)
RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT EXISTS (SELECT FROM wecan.discovery_profiles p WHERE p.user_id = target AND p.visible_since IS NOT NULL)
       AND wecan.may_interact(viewer, target)
$$;
REVOKE ALL ON FUNCTION wecan.can_discover(uuid, uuid) FROM PUBLIC;

-- The text of a profile that a report keeps, or null when the account does not exist or was deleted. It is answered for
-- a hidden profile too, so hiding does not avoid a report.
CREATE FUNCTION wecan.profile_report_copy(account uuid)
RETURNS jsonb
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT jsonb_build_object('displayName', n.display_name, 'username', u.username, 'bio', p.bio)
    FROM wecan.users u
    JOIN wecan.user_profiles n ON n.user_id = u.id
    LEFT JOIN wecan.discovery_profiles p ON p.user_id = u.id
    WHERE u.id = account AND u.status <> 5 AND u.username IS NOT NULL
$$;
REVOKE ALL ON FUNCTION wecan.profile_report_copy(uuid) FROM PUBLIC;

COMMIT;

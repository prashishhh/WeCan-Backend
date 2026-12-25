-- Opportunities, part 1: listings and their check by staff (step D14; Discovery requirements section 11, decisions C5,
-- C20, C23, C25 and C33). Applications follow with part 2.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- The six kinds of listings that the requirements allow. Paid work, lending, fundraising and investments are not
-- among them.
CREATE TABLE wecan.opportunity_categories (
    code text COLLATE "C" PRIMARY KEY CHECK (code ~ '^[a-z0-9]+(-[a-z0-9]+)*$' AND length(code) <= 60),
    name_en text NOT NULL UNIQUE CHECK (name_en ~ '[^[:space:]]'),
    name_ne text NOT NULL UNIQUE CHECK (name_ne ~ '[^[:space:]]'),
    is_active boolean NOT NULL DEFAULT true
);
INSERT INTO wecan.opportunity_categories (code, name_en, name_ne) VALUES
    ('creative-partnership', 'Creative partnership', 'सिर्जनात्मक साझेदारी'),
    ('networking', 'Networking', 'सञ्जाल विस्तार'),
    ('project-collaboration', 'Project collaboration', 'परियोजना सहकार्य'),
    ('skill-exchange', 'Skill exchange', 'सीप आदानप्रदान'),
    ('study', 'Study', 'अध्ययन'),
    ('volunteering', 'Volunteering', 'स्वयंसेवा');

CREATE TABLE wecan.skills (
    code text COLLATE "C" PRIMARY KEY CHECK (code ~ '^[a-z0-9]+(-[a-z0-9]+)*$' AND length(code) <= 60),
    name_en text NOT NULL UNIQUE CHECK (name_en ~ '[^[:space:]]'),
    name_ne text NOT NULL UNIQUE CHECK (name_ne ~ '[^[:space:]]'),
    is_active boolean NOT NULL DEFAULT true
);
INSERT INTO wecan.skills (code, name_en, name_ne) VALUES
    ('accounting', 'Accounting', 'लेखा'),
    ('animation', 'Animation', 'एनिमेसन'),
    ('carpentry', 'Carpentry', 'सिकर्मी काम'),
    ('child-care', 'Child care', 'बाल हेरचाह'),
    ('community-work', 'Community work', 'सामुदायिक काम'),
    ('cooking', 'Cooking', 'पकवान'),
    ('dance', 'Dance', 'नृत्य'),
    ('data-analysis', 'Data analysis', 'डाटा विश्लेषण'),
    ('drawing-and-painting', 'Drawing and painting', 'चित्रकला'),
    ('driving', 'Driving', 'सवारी चालन'),
    ('electrical-work', 'Electrical work', 'विद्युत् काम'),
    ('event-planning', 'Event planning', 'कार्यक्रम व्यवस्थापन'),
    ('farming-and-gardening', 'Farming and gardening', 'खेती र बगैंचा'),
    ('first-aid', 'First aid', 'प्राथमिक उपचार'),
    ('graphic-design', 'Graphic design', 'ग्राफिक डिजाइन'),
    ('guiding-and-trekking', 'Guiding and trekking', 'पथप्रदर्शन र पदयात्रा'),
    ('handicrafts', 'Handicrafts', 'हस्तकला'),
    ('interviewing', 'Interviewing', 'अन्तर्वार्ता'),
    ('marketing', 'Marketing', 'बजार प्रवर्द्धन'),
    ('mobile-apps', 'Mobile apps', 'मोबाइल एप'),
    ('music', 'Music', 'सङ्गीत'),
    ('photography', 'Photography', 'फोटोग्राफी'),
    ('programming', 'Programming', 'प्रोग्रामिङ'),
    ('project-management', 'Project management', 'परियोजना व्यवस्थापन'),
    ('proofreading', 'Proofreading', 'प्रुफरिडिङ'),
    ('public-speaking', 'Public speaking', 'सार्वजनिक वक्तृत्व'),
    ('repair-work', 'Repair work', 'मर्मत काम'),
    ('research', 'Research', 'अनुसन्धान'),
    ('sewing-and-tailoring', 'Sewing and tailoring', 'सिलाइ बुनाइ'),
    ('sign-language', 'Sign language', 'साङ्केतिक भाषा'),
    ('social-media', 'Social media', 'सामाजिक सञ्जाल'),
    ('sound-recording', 'Sound recording', 'ध्वनि रेकर्डिङ'),
    ('sports-coaching', 'Sports coaching', 'खेल प्रशिक्षण'),
    ('teaching', 'Teaching', 'शिक्षण'),
    ('theatre-and-acting', 'Theatre and acting', 'रङ्गमञ्च र अभिनय'),
    ('translation', 'Translation', 'अनुवाद'),
    ('video-editing', 'Video editing', 'भिडियो सम्पादन'),
    ('video-making', 'Video making', 'भिडियो निर्माण'),
    ('web-design', 'Web design', 'वेब डिजाइन'),
    ('writing', 'Writing', 'लेखन');

-- Something that a person looks for others for. state: 1 draft, 2 waiting for staff, 3 published, 4 closed, 5 expired.
-- arrangement: 1 in person, 2 remote, 3 both. closes_at: the deadline, or 60 days after the listing first went public.
-- published_at stays the first time, so a later check neither moves a listing up nor gives it more days. refusal: what
-- staff wrote when they refused the last check. removed_at: staff took it down after a report. It is then shown to
-- nobody.
CREATE TABLE wecan.opportunities (
    id uuid PRIMARY KEY,
    publisher_id uuid NOT NULL REFERENCES wecan.users ON DELETE CASCADE,
    state smallint NOT NULL DEFAULT 1 CHECK (state BETWEEN 1 AND 5),
    title text NOT NULL CHECK (title ~ '[^[:space:]]' AND length(title) <= 80),
    description text NOT NULL CHECK (description ~ '[^[:space:]]' AND length(description) <= 2000),
    category_code text COLLATE "C" NOT NULL REFERENCES wecan.opportunity_categories ON DELETE RESTRICT,
    arrangement smallint NOT NULL CHECK (arrangement BETWEEN 1 AND 3),
    area_code text COLLATE "C" REFERENCES wecan.areas ON DELETE RESTRICT,
    community_id uuid REFERENCES wecan.communities ON DELETE RESTRICT,
    deadline_at timestamptz CHECK (deadline_at > created_at),
    refusal text CHECK (length(refusal) <= 500),
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL CHECK (updated_at >= created_at),
    published_at timestamptz CHECK (published_at >= created_at),
    closes_at timestamptz GENERATED ALWAYS AS (coalesce(deadline_at,
        (published_at AT TIME ZONE 'UTC' + interval '60 days') AT TIME ZONE 'UTC')) STORED,
    reminder_at timestamptz,
    closed_at timestamptz CHECK (closed_at >= created_at),
    removed_at timestamptz,
    CHECK (arrangement = 2 OR area_code IS NOT NULL),
    CHECK (state NOT IN (3, 5) OR published_at IS NOT NULL),
    CHECK ((state > 3) = (closed_at IS NOT NULL)),
    CHECK (removed_at IS NULL OR state > 3)
);
CREATE INDEX opportunities_publisher_idx ON wecan.opportunities(publisher_id, created_at DESC);
CREATE INDEX opportunities_list_idx ON wecan.opportunities(published_at DESC, id DESC) WHERE state = 3;
CREATE INDEX opportunities_community_idx ON wecan.opportunities(community_id, published_at DESC, id DESC)
    WHERE state = 3 AND community_id IS NOT NULL;
CREATE INDEX opportunities_end_idx ON wecan.opportunities(closes_at) WHERE state IN (2, 3);
CREATE INDEX opportunities_reminder_idx ON wecan.opportunities(reminder_at) WHERE state = 3 AND reminder_at IS NOT NULL;
CREATE INDEX opportunities_closed_idx ON wecan.opportunities(closed_at) WHERE state > 3;

-- What a listing looks for. The application allows up to 10.
CREATE TABLE wecan.opportunity_skills (
    opportunity_id uuid NOT NULL REFERENCES wecan.opportunities ON DELETE CASCADE,
    skill_code text COLLATE "C" NOT NULL REFERENCES wecan.skills ON DELETE RESTRICT,
    PRIMARY KEY (opportunity_id, skill_code)
);
CREATE INDEX opportunity_skills_skill_idx ON wecan.opportunity_skills(skill_code);

-- kind 41: staff approved a listing, 42: refused it, 43: it was to close before staff decided, 44: it is about to close.
-- The recipient is the publisher, and the subject the listing.
ALTER TABLE wecan.outbox_events DROP CONSTRAINT outbox_events_kind_check;
ALTER TABLE wecan.outbox_events ADD CONSTRAINT outbox_events_kind_check CHECK (kind BETWEEN 1 AND 44);
ALTER TABLE wecan.notifications DROP CONSTRAINT notifications_kind_check;
ALTER TABLE wecan.notifications ADD CONSTRAINT notifications_kind_check CHECK (kind BETWEEN 1 AND 44);

-- Decision C20: nobody reads a text that staff did not check. A changed title or description takes a published listing
-- off the list by itself, so the role of Opportunities cannot publish around the check.
CREATE FUNCTION wecan.recheck_opportunity()
RETURNS trigger
LANGUAGE plpgsql
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    NEW.state := 2;
    NEW.reminder_at := NULL;
    RETURN NEW;
END $$;
REVOKE ALL ON FUNCTION wecan.recheck_opportunity() FROM PUBLIC;
CREATE TRIGGER recheck_opportunity BEFORE UPDATE OF title, description ON wecan.opportunities
    FOR EACH ROW WHEN (OLD.state = 3 AND (NEW.title <> OLD.title OR NEW.description <> OLD.description))
    EXECUTE FUNCTION wecan.recheck_opportunity();

-- Listings are the third kind of content that staff check, with the number they have in wecan.reports.
ALTER TABLE wecan.content_checks DROP CONSTRAINT content_checks_target_type_check;
ALTER TABLE wecan.content_checks ADD CONSTRAINT content_checks_target_type_check CHECK (target_type IN (8, 11, 13));
CREATE OR REPLACE FUNCTION wecan.send_check(kind smallint, target uuid, owner uuid, copy jsonb, moment timestamptz)
RETURNS void
LANGUAGE sql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    UPDATE wecan.communities SET state = 2, refusal = NULL WHERE kind = 8 AND id = target AND state = 1;
    UPDATE wecan.events SET state = 2, refusal = NULL WHERE kind = 11 AND id = target AND state = 1;
    UPDATE wecan.opportunities SET state = 2, refusal = NULL WHERE kind = 13 AND id = target AND state = 1;
    INSERT INTO wecan.content_checks (id, target_type, target_id, owner_id, content, sent_at)
    VALUES (gen_random_uuid(), kind, target, owner, copy, moment)
$$;

-- As before, now also for listings. One that was to close by now is not decided any more.
CREATE OR REPLACE FUNCTION wecan.decide_check(check_id uuid, approved boolean, message text, staff uuid,
                                              moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    item wecan.content_checks;
BEGIN
    SELECT * INTO item FROM wecan.content_checks WHERE id = check_id;
    PERFORM FROM wecan.users WHERE id = item.owner_id AND status = 1 FOR SHARE;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    CASE item.target_type
    WHEN 8 THEN
        PERFORM FROM wecan.communities WHERE id = item.target_id FOR UPDATE;
    WHEN 11 THEN
        PERFORM FROM wecan.events WHERE id = item.target_id AND state = 2 AND starts_at > moment FOR UPDATE;
    WHEN 13 THEN
        PERFORM FROM wecan.opportunities
        WHERE id = item.target_id AND state = 2 AND (closes_at IS NULL OR closes_at > moment) FOR UPDATE;
    END CASE;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    UPDATE wecan.content_checks
    SET decided_at = greatest(moment, sent_at), decided_by = staff, is_approved = approved
    WHERE id = check_id AND decided_at IS NULL;
    IF NOT FOUND THEN
        RETURN false;
    END IF;
    CASE item.target_type
    WHEN 8 THEN
        UPDATE wecan.communities
        SET state = CASE WHEN approved THEN 3 ELSE 1 END,
            opened_at = CASE WHEN approved THEN greatest(moment, created_at) END,
            refusal = CASE WHEN approved THEN NULL ELSE message END
        WHERE id = item.target_id AND state = 2;
    WHEN 11 THEN
        UPDATE wecan.events
        SET state = CASE WHEN approved THEN 3 ELSE 1 END,
            published_at = CASE WHEN approved THEN greatest(moment, created_at) END,
            reminder_at = CASE WHEN approved THEN wecan.reminder_time(starts_at, moment) END,
            refusal = CASE WHEN approved THEN NULL ELSE message END
        WHERE id = item.target_id AND state = 2;
    WHEN 13 THEN
        UPDATE wecan.opportunities
        SET state = CASE WHEN approved THEN 3 ELSE 1 END,
            published_at = CASE WHEN approved THEN coalesce(published_at, greatest(moment, created_at))
                                ELSE published_at END,
            reminder_at = CASE WHEN approved
                               THEN wecan.reminder_time(coalesce(closes_at, moment + interval '60 days'), moment) END,
            refusal = CASE WHEN approved THEN NULL ELSE message END
        WHERE id = item.target_id AND state = 2;
    END CASE;
    RETURN FOUND;
END $$;

-- A listing whose closing time passes while it waits is not decided any more, and its publisher is told. A new one is a
-- draft again. One that others knew already has expired.
CREATE FUNCTION wecan.expire_opportunity_check(opportunity uuid, moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    publisher uuid;
BEGIN
    UPDATE wecan.opportunities
    SET state = CASE WHEN published_at IS NULL THEN 1 ELSE 5 END,
        closed_at = CASE WHEN published_at IS NOT NULL THEN greatest(closes_at, created_at) END
    WHERE id = opportunity AND state = 2 AND closes_at <= moment
    RETURNING publisher_id INTO publisher;
    IF publisher IS NULL THEN
        RETURN false;
    END IF;
    PERFORM wecan.withdraw_check(13::smallint, opportunity);
    INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
    VALUES (43, publisher, opportunity, false, moment);
    RETURN true;
END $$;
REVOKE ALL ON FUNCTION wecan.expire_opportunity_check(uuid, timestamptz) FROM PUBLIC;

-- Closes (4) or expires (5) a listing, whoever or whatever ends it. Its check and its reminder end with it.
CREATE FUNCTION wecan.close_opportunity(opportunity uuid, new_state smallint, moment timestamptz)
RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
DECLARE
    was wecan.opportunities;
BEGIN
    SELECT * INTO was FROM wecan.opportunities WHERE id = opportunity AND state <= 3 FOR UPDATE;
    IF was.id IS NULL THEN
        RETURN false;
    END IF;
    UPDATE wecan.opportunities SET state = new_state, closed_at = greatest(moment, created_at) WHERE id = opportunity;
    PERFORM wecan.withdraw_check(13::smallint, opportunity);
    INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
    VALUES (44, was.publisher_id, opportunity, true, moment);
    RETURN true;
END $$;
REVOKE ALL ON FUNCTION wecan.close_opportunity(uuid, smallint, timestamptz) FROM PUBLIC;

-- An account that stops being active closes the listings that others know (decision C25). A trigger does this, so no way
-- of deactivating, suspending or deleting can forget it. Nothing returns with the account. A new listing that waits for
-- staff is kept as a draft is, and staff do not see it meanwhile.
CREATE FUNCTION wecan.end_opportunities_with_account()
RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
BEGIN
    PERFORM wecan.close_opportunity(o.id, 4::smallint, statement_timestamp())
    FROM (SELECT id FROM wecan.opportunities
          WHERE publisher_id = NEW.id AND published_at IS NOT NULL AND state IN (2, 3)
          ORDER BY id FOR UPDATE) o;
    RETURN NULL;
END $$;
REVOKE ALL ON FUNCTION wecan.end_opportunities_with_account() FROM PUBLIC;
CREATE TRIGGER end_opportunities_with_account AFTER UPDATE OF status ON wecan.users
    FOR EACH ROW WHEN (OLD.status = 1 AND NEW.status <> 1) EXECUTE FUNCTION wecan.end_opportunities_with_account();

-- Type 13 is a listing that was published at some time, for anyone but its publisher. It can still be reported while a
-- changed text waits for staff, so an edit is no way around a report. The rest is as before.
ALTER TABLE wecan.reports DROP CONSTRAINT reports_target_type_check;
ALTER TABLE wecan.reports ADD CONSTRAINT reports_target_type_check CHECK (target_type BETWEEN 1 AND 13);
CREATE OR REPLACE FUNCTION wecan.report_target(reporter uuid, target_type smallint, target_id uuid)
RETURNS TABLE (subject_id uuid, content_copy jsonb)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT target_id, copy FROM wecan.profile_report_copy(target_id) copy
    WHERE target_type = 1 AND copy IS NOT NULL
    UNION ALL
    SELECT c.requester_id, copy || jsonb_build_object('introduction', c.introduction)
    FROM wecan.connections c CROSS JOIN LATERAL wecan.profile_report_copy(c.requester_id) copy
    WHERE target_type = 2 AND c.id = target_id AND reporter IN (c.low_id, c.high_id) AND reporter <> c.requester_id
      AND copy IS NOT NULL
    UNION ALL
    SELECT m.sender_id, jsonb_build_object('displayName', n.display_name, 'username', u.username, 'text', m.text,
                                           'sentAt', m.sent_at)
    FROM wecan.messages m
    JOIN wecan.conversation_members r ON r.conversation_id = m.conversation_id AND r.user_id = reporter
    JOIN wecan.users u ON u.id = m.sender_id
    JOIN wecan.user_profiles n ON n.user_id = m.sender_id
    WHERE target_type = 3 AND m.id = target_id AND m.sender_id <> reporter
    UNION ALL
    SELECT f.owner_id, copy || jsonb_build_object('photos', jsonb_build_array(f.id))
    FROM wecan.media_files f CROSS JOIN LATERAL wecan.profile_report_copy(f.owner_id) copy
    WHERE target_type = 4 AND f.id = target_id AND f.purpose = 1 AND f.state = 2 AND f.owner_id <> reporter
      AND copy IS NOT NULL
    UNION ALL
    SELECT s.user_id, copy || jsonb_build_object('note', s.note)
    FROM wecan.now_sessions s CROSS JOIN LATERAL wecan.profile_report_copy(s.user_id) copy
    WHERE target_type = 5 AND s.id = target_id AND s.user_id <> reporter AND copy IS NOT NULL
    UNION ALL
    SELECT i.inviter_id, copy || jsonb_build_object('note', i.note)
    FROM wecan.now_invitations i
    JOIN wecan.now_sessions s ON s.id = i.session_id AND s.user_id = reporter
    CROSS JOIN LATERAL wecan.profile_report_copy(i.inviter_id) copy
    WHERE target_type = 6 AND i.id = target_id AND copy IS NOT NULL
    UNION ALL
    SELECT a.host_id, copy || jsonb_build_object('title', a.title, 'description', a.description,
                                                 'details', concat_ws(E'\n', a.meeting_place, a.cost_note))
    FROM wecan.activities a CROSS JOIN LATERAL wecan.profile_report_copy(a.host_id) copy
    WHERE target_type = 7 AND a.id = target_id AND a.host_id <> reporter AND a.published_at IS NOT NULL
      AND copy IS NOT NULL
    UNION ALL
    SELECT o.user_id, copy || jsonb_build_object('title', c.name, 'description', c.description, 'details', c.rules,
                                                 'cover', wecan.shown_cover(c.id))
    FROM wecan.communities c
    JOIN wecan.community_members o ON o.community_id = c.id AND o.role = 4 AND o.user_id <> reporter
    CROSS JOIN LATERAL wecan.profile_report_copy(o.user_id) copy
    WHERE target_type = 8 AND c.id = target_id AND c.opened_at IS NOT NULL AND copy IS NOT NULL
      AND (c.visibility < 3 OR EXISTS (SELECT FROM wecan.community_members m
                                       WHERE m.community_id = c.id AND m.user_id = reporter AND m.state IN (2, 7)))
    UNION ALL
    SELECT p.author_id, jsonb_build_object('displayName', n.display_name, 'username', u.username, 'title', c.name,
                                           'text', p.text, 'sentAt', p.created_at)
    FROM wecan.community_posts p
    JOIN wecan.communities c ON c.id = p.community_id
    JOIN wecan.users u ON u.id = p.author_id
    JOIN wecan.user_profiles n ON n.user_id = p.author_id
    WHERE target_type = 9 AND p.id = target_id AND p.text IS NOT NULL AND p.author_id <> reporter
      AND wecan.reads_community(reporter, p.community_id)
    UNION ALL
    SELECT r.author_id, jsonb_build_object('displayName', n.display_name, 'username', u.username, 'title', c.name,
                                           'text', r.text, 'sentAt', r.created_at)
    FROM wecan.community_replies r
    JOIN wecan.community_posts p ON p.id = r.post_id
    JOIN wecan.communities c ON c.id = p.community_id
    JOIN wecan.users u ON u.id = r.author_id
    JOIN wecan.user_profiles n ON n.user_id = r.author_id
    WHERE target_type = 10 AND r.id = target_id AND r.text IS NOT NULL AND r.author_id <> reporter
      AND wecan.reads_community(reporter, p.community_id)
    UNION ALL
    SELECT e.organizer_id, copy || jsonb_build_object('title', e.title, 'description', e.description, 'details',
               concat_ws(E'\n', e.venue, e.online_link,
                         (SELECT string_agg(n.text, E'\n' ORDER BY n.created_at)
                          FROM (SELECT text, created_at FROM wecan.event_updates WHERE event_id = e.id
                                ORDER BY created_at DESC LIMIT 10) n)),
               'cover', wecan.shown_cover(e.id))
    FROM wecan.events e CROSS JOIN LATERAL wecan.profile_report_copy(e.organizer_id) copy
    WHERE target_type = 11 AND e.id = target_id AND e.organizer_id <> reporter AND e.published_at IS NOT NULL
      AND copy IS NOT NULL
    UNION ALL
    SELECT NULL, jsonb_build_object('title', p.name, 'details', concat_ws(E'\n', p.address, p.opening_hours))
    FROM wecan.places p
    WHERE target_type = 12 AND p.id = target_id AND p.state = 2
    UNION ALL
    SELECT o.publisher_id, copy || jsonb_build_object('title', o.title, 'description', o.description)
    FROM wecan.opportunities o CROSS JOIN LATERAL wecan.profile_report_copy(o.publisher_id) copy
    WHERE target_type = 13 AND o.id = target_id AND o.publisher_id <> reporter AND o.published_at IS NOT NULL
      AND copy IS NOT NULL
$$;

-- 13: the listing is closed and shown to nobody. The other kinds are as before.
CREATE OR REPLACE FUNCTION wecan.remove_reported_content(target_type smallint, target_id uuid, removed_at timestamptz)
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
    WHEN 4 THEN
        PERFORM wecan.remove_photo(target_id, removed_at);
    WHEN 5 THEN
        UPDATE wecan.now_sessions SET note = NULL WHERE id = target_id;
    WHEN 6 THEN
        UPDATE wecan.now_invitations SET note = NULL WHERE id = target_id;
    WHEN 7 THEN
        PERFORM wecan.close_activity(target_id, 4::smallint, removed_at);
        UPDATE wecan.activities SET removed_at = remove_reported_content.removed_at WHERE id = target_id;
    WHEN 8 THEN
        PERFORM wecan.close_community(target_id, removed_at);
        UPDATE wecan.communities SET removed_at = remove_reported_content.removed_at WHERE id = target_id;
    WHEN 9 THEN
        UPDATE wecan.community_posts SET text = NULL, deleted_at = greatest(removed_at, created_at)
        WHERE id = target_id AND text IS NOT NULL;
    WHEN 10 THEN
        UPDATE wecan.community_replies SET text = NULL, deleted_at = greatest(removed_at, created_at)
        WHERE id = target_id AND text IS NOT NULL;
    WHEN 11 THEN
        PERFORM wecan.close_event(target_id, 5::smallint, removed_at);
        UPDATE wecan.events SET removed_at = remove_reported_content.removed_at WHERE id = target_id;
    WHEN 13 THEN
        PERFORM wecan.close_opportunity(target_id, 4::smallint, removed_at);
        UPDATE wecan.opportunities SET removed_at = remove_reported_content.removed_at WHERE id = target_id;
    END CASE;
END $$;

COMMIT;

-- Made-up data for the load test: 20,000 people who appear, and what they would have published and written after some
-- months. Every row is new and nothing in it belongs to a real person. {moment} is the time of the test's clock.
BEGIN;
SET LOCAL session_replication_role = replica;

CREATE TEMP TABLE areas ON COMMIT DROP AS
SELECT code, row_number() OVER (ORDER BY code) - 1 AS n FROM wecan.areas WHERE kind > 2;
-- One of three people lives in one of ten areas, as in big cities.
CREATE FUNCTION pg_temp.area_of(number bigint) RETURNS text LANGUAGE sql STABLE AS $$
    SELECT code FROM areas WHERE n = CASE WHEN number % 3 = 0 THEN number % 10 ELSE (number * 7) % (SELECT count(*) FROM areas) END
$$;
CREATE TEMP TABLE people ON COMMIT DROP AS
SELECT n AS number, gen_random_uuid() AS id, pg_temp.area_of(n) AS area FROM generate_series(1::bigint, 20000) n;
CREATE UNIQUE INDEX ON people(number);
CREATE FUNCTION pg_temp.choice(kinds text, number bigint) RETURNS text LANGUAGE sql STABLE AS $$
    SELECT CASE kinds
        WHEN 'activity' THEN (ARRAY(SELECT code FROM wecan.activity_categories ORDER BY code))[1 + number % 15]
        WHEN 'place' THEN (ARRAY(SELECT code FROM wecan.place_categories ORDER BY code))[1 + number % 12]
        ELSE (ARRAY(SELECT code FROM wecan.opportunity_categories ORDER BY code))[1 + number % 6] END
$$;

INSERT INTO wecan.users (id, display_name, status, username, normalized_username, security_stamp, concurrency_stamp)
SELECT id, 'Person ' || number, 1, 'load.person.' || number, 'LOAD.PERSON.' || number, id::text, id::text FROM people;
INSERT INTO wecan.user_profiles (user_id, display_name, full_name, date_of_birth)
SELECT id, 'Person ' || number, 'Person ' || number, date '1970-01-01' + (number % 12000)::integer FROM people;
INSERT INTO wecan.discovery_profiles (user_id, area_code, bio, show_age, visible_since, consent_document_id, created_at,
                                      updated_at)
SELECT id, area, 'I like walks, tea and good company.', number % 2 = 0, {moment}, d.document, {moment}, {moment}
FROM people CROSS JOIN (SELECT consent_document_id AS document FROM wecan.discovery_profiles
                        WHERE consent_document_id IS NOT NULL LIMIT 1) d;
INSERT INTO wecan.user_intents (user_id, intent)
SELECT DISTINCT id, 1 + (number * k) % 7 FROM people CROSS JOIN generate_series(1, 3) k;
INSERT INTO wecan.user_interests (user_id, interest_code)
SELECT DISTINCT p.id, i.code FROM people p CROSS JOIN generate_series(1, 5) k
JOIN (SELECT code, row_number() OVER (ORDER BY code) - 1 AS n FROM wecan.interests) i ON i.n = (p.number * k) % 40;
INSERT INTO wecan.media_files (id, owner_id, purpose, storage_key, state, position, shows_face, uploaded_at, decided_at)
SELECT gen_random_uuid(), id, 1, replace(gen_random_uuid()::text, '-', ''), 2, 1, true, {moment}, {moment} FROM people;

INSERT INTO wecan.blocks (blocker_id, blocked_id, created_at)
SELECT a.id, b.id, {moment} FROM people a JOIN people b ON b.number = 1 + (a.number * 13) % 20000 AND b.id <> a.id;
INSERT INTO wecan.now_sessions (id, user_id, status, intents, area_code, audience, starts_at, ends_at)
SELECT gen_random_uuid(), id, 1, ARRAY[1, 2]::smallint[], area, 1, {moment}, {moment} + interval '2 hours'
FROM people WHERE number % 10 = 0;

INSERT INTO wecan.activities (id, host_id, state, title, description, category_code, area_code, starts_at, ends_at,
                              time_zone, meeting_place, capacity, joining, visibility, created_at, updated_at,
                              published_at, closed_at, search_words)
SELECT gen_random_uuid(), p.id, s.state, t.title, t.description, c.code, p.area, w.at, w.at + interval '3 hours',
       'Asia/Kathmandu', 'The north gate', 10, 1, 1, {moment} - interval '90 days', {moment} - interval '90 days',
       {moment} - interval '90 days', CASE WHEN s.state = 3 THEN {moment} END,
       wecan.search_words('activity_categories', c.code, p.area, t.title, t.description)
FROM generate_series(1::bigint, 30000) n
JOIN people p ON p.number = 1 + n % 20000
CROSS JOIN LATERAL (SELECT CASE WHEN n % 3 = 0 THEN 2 ELSE 3 END AS state) s
CROSS JOIN LATERAL (SELECT {moment} + (CASE WHEN n % 3 = 0 THEN 1 ELSE -1 END) * (1 + n % 1400) * interval '1 hour' AS at) w
CROSS JOIN LATERAL (SELECT 'Morning walk ' || n AS title, 'An easy walk along the river, then tea.' AS description) t
CROSS JOIN LATERAL (SELECT pg_temp.choice('activity', n) AS code) c;
INSERT INTO wecan.activity_members (activity_id, user_id, state, created_at, joined_at)
SELECT DISTINCT ON (a.id, p.id) a.id, p.id, 2, {moment}, {moment}
FROM (SELECT id, host_id, row_number() OVER () AS n FROM wecan.activities) a CROSS JOIN generate_series(1, 4) k
JOIN people p ON p.number = 1 + (a.n * k * 17) % 20000 AND p.id <> a.host_id;

INSERT INTO wecan.communities (id, state, name, description, rules, category_code, scope, area_code, visibility, joining,
                               founder_id, created_at, updated_at, opened_at, search_words)
SELECT gen_random_uuid(), 3, t.name, t.description, 'Be kind.', c.code, CASE WHEN n % 5 = 0 THEN 3 ELSE 1 END, w.area,
       1 + n % 2, 1, p.id, {moment} - interval '90 days', {moment}, {moment} - n * interval '1 minute',
       wecan.search_words('activity_categories', c.code, w.area, t.name, t.description)
FROM generate_series(1::bigint, 3000) n
JOIN people p ON p.number = n
CROSS JOIN LATERAL (SELECT CASE WHEN n % 5 <> 0 THEN p.area END AS area) w
CROSS JOIN LATERAL (SELECT 'Lakeside walkers ' || n AS name, 'People who like to walk by the lake.' AS description) t
CROSS JOIN LATERAL (SELECT pg_temp.choice('activity', n) AS code) c;
INSERT INTO wecan.community_members (community_id, user_id, role, state, created_at, joined_at, role_at)
SELECT id, founder_id, 4, 2, {moment}, {moment}, {moment} FROM wecan.communities;
INSERT INTO wecan.community_members (community_id, user_id, role, state, created_at, joined_at, role_at)
SELECT DISTINCT ON (c.id, p.id) c.id, p.id, 1, 2, {moment}, {moment}, {moment}
FROM (SELECT id, founder_id, row_number() OVER () AS n FROM wecan.communities) c CROSS JOIN generate_series(1, 40) k
JOIN people p ON p.number = 1 + (c.n * k * 7) % 20000 AND p.id <> c.founder_id;
INSERT INTO wecan.community_posts (id, community_id, author_id, client_id, text, created_at)
SELECT gen_random_uuid(), m.community_id, m.user_id, gen_random_uuid(), 'Who brings the tea?', {moment} - random() * interval '60 days'
FROM wecan.community_members m;

INSERT INTO wecan.events (id, organizer_id, state, title, description, category_code, area_code, starts_at, ends_at,
                          time_zone, venue, capacity, visibility, created_at, updated_at, published_at, search_words)
SELECT gen_random_uuid(), p.id, 3, t.title, t.description, c.code, p.area, w.at, w.at + interval '3 hours',
       'Asia/Kathmandu', 'The boat house', 100, 1, {moment} - interval '30 days', {moment}, {moment} - interval '30 days',
       wecan.search_words('activity_categories', c.code, p.area, t.title, t.description, 'The boat house')
FROM generate_series(1::bigint, 8000) n
JOIN people p ON p.number = n
CROSS JOIN LATERAL (SELECT {moment} + (1 + n % 2000) * interval '1 hour' AS at) w
CROSS JOIN LATERAL (SELECT 'Lake clean-up ' || n AS title, 'Two hours of work, then tea for everybody.' AS description) t
CROSS JOIN LATERAL (SELECT pg_temp.choice('activity', n) AS code) c;
INSERT INTO wecan.event_registrations (event_id, user_id, state, registered_at)
SELECT DISTINCT ON (e.id, p.id) e.id, p.id, 1, {moment}
FROM (SELECT id, organizer_id, row_number() OVER () AS n FROM wecan.events) e CROSS JOIN generate_series(1, 20) k
JOIN people p ON p.number = 1 + (e.n * k * 11) % 20000 AND p.id <> e.organizer_id;

INSERT INTO wecan.places (id, source, state, name, category_code, address, area_code, latitude, longitude, created_at,
                          updated_at, checked_at, search_words)
SELECT gen_random_uuid(), 2, 2, 'Himalayan Café ' || n, c.code, 'Tridevi Marg', w.area, 27.7, 85.3, {moment}, {moment},
       {moment}, wecan.search_words('place_categories', c.code, w.area, 'Himalayan Café ' || n, 'Tridevi Marg')
FROM generate_series(1::bigint, 40000) n
CROSS JOIN LATERAL (SELECT pg_temp.area_of(n) AS area) w
CROSS JOIN LATERAL (SELECT pg_temp.choice('place', n) AS code) c;

INSERT INTO wecan.opportunities (id, publisher_id, state, title, description, category_code, arrangement, area_code,
                                 created_at, updated_at, published_at, search_words)
SELECT gen_random_uuid(), p.id, 3, t.title, t.description, c.code, 1, p.area, {moment} - interval '30 days', {moment},
       {moment} - n * interval '1 minute', wecan.search_words('opportunity_categories', c.code, p.area, t.title,
                                                              t.description)
FROM generate_series(1::bigint, 8000) n
JOIN people p ON p.number = n
CROSS JOIN LATERAL (SELECT 'Photographer wanted ' || n AS title, 'We make a small book about the old town.' AS description) t
CROSS JOIN LATERAL (SELECT pg_temp.choice('opportunity', n) AS code) c;
INSERT INTO wecan.opportunity_skills (opportunity_id, skill_code)
SELECT DISTINCT o.id, s.code FROM (SELECT id, row_number() OVER () AS n FROM wecan.opportunities) o
CROSS JOIN generate_series(1, 3) k
JOIN (SELECT code, row_number() OVER (ORDER BY code) - 1 AS n FROM wecan.skills) s ON s.n = (o.n * k) % 40;

-- The people who test: each has 60 connections with a chat of 100 messages, and 100 notifications.
CREATE TEMP TABLE testers ON COMMIT DROP AS
SELECT user_id AS id, row_number() OVER (ORDER BY user_id) AS number FROM wecan.discovery_profiles
WHERE visible_since IS NOT NULL AND user_id NOT IN (SELECT id FROM people);
CREATE TEMP TABLE pairs ON COMMIT DROP AS
SELECT gen_random_uuid() AS connection, gen_random_uuid() AS chat, t.id AS tester, p.id AS other, k
FROM testers t CROSS JOIN generate_series(1, 60) k JOIN people p ON p.number = 1 + (t.number * 100 + k) % 20000;
INSERT INTO wecan.connections (id, low_id, high_id, requester_id, status, created_at, expires_at, accepted_at)
SELECT connection, least(tester, other), greatest(tester, other), other, 2, {moment} - interval '9 days',
       {moment} + interval '5 days', {moment} - k * interval '1 hour' FROM pairs;
INSERT INTO wecan.conversations (id, kind, low_id, high_id, last_sequence, created_at, last_activity_at)
SELECT chat, 1, least(tester, other), greatest(tester, other), 100, {moment} - interval '9 days',
       {moment} - k * interval '1 minute' FROM pairs;
INSERT INTO wecan.conversation_links (kind, source_id, conversation_id, started_at)
SELECT 1, connection, chat, {moment} - interval '9 days' FROM pairs;
INSERT INTO wecan.conversation_members (conversation_id, user_id, joined_at, last_read_sequence)
SELECT chat, member, {moment} - interval '9 days', 50 FROM pairs CROSS JOIN LATERAL (VALUES (tester), (other)) m (member);
INSERT INTO wecan.messages (id, conversation_id, sequence, sender_id, text, sent_at)
SELECT gen_random_uuid(), chat, s, CASE WHEN s % 2 = 0 THEN tester ELSE other END, 'See you at the gate.',
       {moment} - (101 - s) * interval '1 minute' FROM pairs CROSS JOIN generate_series(1, 100) s;
INSERT INTO wecan.notifications (id, event_id, kind, user_id, actor_id, subject_id, created_at)
SELECT gen_random_uuid(), 1000000000 + row_number() OVER (), 2, tester, other, connection, {moment} - k * interval '1 minute'
FROM pairs;
COMMIT;
ANALYZE;

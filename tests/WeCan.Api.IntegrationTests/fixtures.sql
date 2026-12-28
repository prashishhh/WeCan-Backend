CREATE ROLE wecan_reader LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_reader;
GRANT SELECT (id, issuer, subject, status, is_suspended) ON wecan.users TO wecan_reader;
GRANT SELECT (user_id, display_name) ON wecan.user_profiles TO wecan_reader;

CREATE ROLE wecan_writer LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_writer;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA wecan TO wecan_writer;
GRANT USAGE ON ALL SEQUENCES IN SCHEMA wecan TO wecan_writer;

REVOKE UPDATE, DELETE ON wecan.user_consents, wecan.user_security_events FROM wecan_writer;
REVOKE INSERT, UPDATE, DELETE ON wecan.consent_documents FROM wecan_writer;
INSERT INTO wecan.consent_documents (id, document_type, version, document_url, published_at, is_material)
VALUES (gen_random_uuid(), 'terms', '1', 'https://example.invalid/terms', now(), true),
       (gen_random_uuid(), 'privacy', '1', 'https://example.invalid/privacy', now(), true),
       (gen_random_uuid(), 'marketing', '2026-12', 'https://example.invalid/marketing', now(), false),
       (gen_random_uuid(), 'marketing', 'scheduled', 'https://example.invalid/future', now() + interval '1 day', false),
       (gen_random_uuid(), 'fitness', '1', 'https://example.invalid/fitness', now(), true),
       (gen_random_uuid(), 'health_data', '1', 'https://example.invalid/health-data', now(), true),
       (gen_random_uuid(), 'band_collection', '1', 'https://example.invalid/band-collection', now(), true),
       (gen_random_uuid(), 'discovery', '1', 'https://example.invalid/discovery', now(), true),
       (gen_random_uuid(), 'discovery', 'scheduled', 'https://example.invalid/later', now() + interval '1 day', true);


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
       (gen_random_uuid(), 'privacy', '1', 'https://example.invalid/privacy', now(), true);

-- Registration start may only add drafts, challenges and sends, and read send times for quotas.
CREATE ROLE wecan_registration LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_registration;
GRANT INSERT ON wecan.pending_registrations, wecan.verification_challenges, wecan.verification_sends
    TO wecan_registration;
GRANT SELECT (destination_key, sent_at) ON wecan.verification_sends TO wecan_registration;

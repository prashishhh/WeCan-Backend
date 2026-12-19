CREATE ROLE wecan_reader LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_reader;
GRANT SELECT ON wecan.users TO wecan_reader;

INSERT INTO wecan.users (id, issuer, subject, display_name, is_suspended) VALUES
('00000000-0000-0000-0000-000000000001', 'https://identity.example.invalid', 'alice', 'Alice', false),
('00000000-0000-0000-0000-000000000002', 'https://identity.example.invalid', 'bob', 'Bob', false),
('00000000-0000-0000-0000-000000000003', 'https://identity.example.invalid', 'paused', 'Private', true),
('00000000-0000-0000-0000-000000000004', 'https://other.example.invalid', 'foreign', 'Other issuer', false);

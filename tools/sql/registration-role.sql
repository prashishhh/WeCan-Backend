-- Least-privilege role for the registration endpoints, shared by the test cluster and the local database.
-- Production grants must match. Review every change here as a security change.
CREATE ROLE wecan_registration LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_registration;

-- Drafts: created by start, marked verified by verify. Profile steps never change the deadline.
GRANT INSERT ON wecan.pending_registrations TO wecan_registration;
-- The method picks the delivery channel for resends and the account lookup for verify.
GRANT SELECT (id, method, destination, expires_at, verified_at), UPDATE (verified_at)
    ON wecan.pending_registrations TO wecan_registration;

GRANT SELECT (full_name, display_name, date_of_birth, username),
      UPDATE (full_name, display_name, date_of_birth, username)
    ON wecan.pending_registrations TO wecan_registration;

-- Read only current registration policies. Closure cannot delete arbitrary drafts or send history.
GRANT SELECT ON wecan.current_registration_documents TO wecan_registration;
GRANT EXECUTE ON FUNCTION wecan.close_ineligible_registration(uuid, uuid, timestamptz) TO wecan_registration;

-- Codes: added by start and resend, checked and ended by verify.
GRANT INSERT ON wecan.verification_challenges TO wecan_registration;
GRANT SELECT (id, pending_registration_id, purpose, destination_key, code_verifier, created_at, expires_at,
              failed_attempts, invalidated_at),
      UPDATE (failed_attempts, invalidated_at)
    ON wecan.verification_challenges TO wecan_registration;

-- Send history for quotas. Append only.
GRANT INSERT ON wecan.verification_sends TO wecan_registration;
GRANT SELECT (destination_key, sent_at) ON wecan.verification_sends TO wecan_registration;

-- Registration tokens: matched by keyed verifier and revoked on re-verification. Closing an
-- ineligible draft deletes its tokens through wecan.close_ineligible_registration.
GRANT INSERT ON wecan.registration_tokens TO wecan_registration;
GRANT SELECT (id, pending_registration_id, token_verifier, issued_at, expires_at, revoked_at), UPDATE (revoked_at)
    ON wecan.registration_tokens TO wecan_registration;

-- Idempotency records for start and resend.
GRANT SELECT, INSERT, UPDATE, DELETE ON wecan.registration_idempotency TO wecan_registration;

-- Check contact ownership and handle availability without reading account credentials or profiles.
GRANT SELECT (normalized_email, phone_number, normalized_username) ON wecan.users TO wecan_registration;
GRANT SELECT (username, release_at) ON wecan.username_holds TO wecan_registration;

-- Consent decisions on the draft: replaced as a set by the consent step. Published documents are read-only here.
-- Document versions are read through a view, so the role never reads consent_documents itself.
GRANT SELECT, INSERT, UPDATE, DELETE ON wecan.pending_registration_consents TO wecan_registration;
GRANT SELECT ON wecan.registration_document_versions TO wecan_registration;

-- Security events for start, verification and wrong codes. The role cannot set an account or session, and cannot
-- read, change or delete events.
GRANT INSERT (id, event_type, created_at) ON wecan.user_security_events TO wecan_registration;

-- The banned words, which the names of a new account are checked against.
GRANT SELECT (word, is_active) ON wecan.banned_words TO wecan_registration;

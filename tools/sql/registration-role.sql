-- Least-privilege role for the registration endpoints, shared by the test cluster and the local database.
-- Production grants must match. Review every change here as a security change.
CREATE ROLE wecan_registration LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_registration;

-- Drafts: created by start, marked verified by verify. Saved profile fields are not readable yet.
GRANT INSERT ON wecan.pending_registrations TO wecan_registration;
GRANT SELECT (id, destination, expires_at, verified_at), UPDATE (verified_at)
    ON wecan.pending_registrations TO wecan_registration;

-- Codes: added by start and resend, checked and ended by verify.
GRANT INSERT ON wecan.verification_challenges TO wecan_registration;
GRANT SELECT (id, pending_registration_id, purpose, destination_key, code_verifier, created_at, expires_at,
              failed_attempts, invalidated_at),
      UPDATE (failed_attempts, invalidated_at)
    ON wecan.verification_challenges TO wecan_registration;

-- Send history for quotas. Append only.
GRANT INSERT ON wecan.verification_sends TO wecan_registration;
GRANT SELECT (destination_key, sent_at) ON wecan.verification_sends TO wecan_registration;

-- Registration tokens: issued and revoked by verify. Verifiers are never read back here.
GRANT INSERT ON wecan.registration_tokens TO wecan_registration;
GRANT SELECT (pending_registration_id, issued_at, revoked_at), UPDATE (revoked_at)
    ON wecan.registration_tokens TO wecan_registration;

-- Idempotency records for start and resend.
GRANT SELECT, INSERT, UPDATE, DELETE ON wecan.registration_idempotency TO wecan_registration;

-- Whether a verified email already belongs to an account. No other account data.
GRANT SELECT (normalized_email) ON wecan.users TO wecan_registration;

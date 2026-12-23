BEGIN;
SET LOCAL lock_timeout = '5s';

-- Publish only the current registration documents. The API cannot inspect scheduled versions
-- or unrelated policies. Publication time takes precedence over lexical version ordering.
CREATE VIEW wecan.current_registration_documents WITH (security_barrier = true) AS
SELECT DISTINCT ON (document_type) id, document_type, version, document_url
FROM wecan.consent_documents
WHERE document_type IN ('terms', 'privacy', 'marketing') AND published_at <= statement_timestamp()
ORDER BY document_type, published_at DESC, id DESC;

-- The registration role has no table DELETE privilege. Restrict closure to one verified draft
-- paired with its live credential. The caller locks both rows and supplies the checked UTC instant.
-- Both deadlines are also checked against the database clock, so an earlier caller-supplied instant
-- cannot close a draft whose credential has already expired.
-- Cascades remove all credentials and challenges. Independent send history remains intact.
CREATE FUNCTION wecan.close_ineligible_registration(draft_id uuid, credential_id uuid, checked_at timestamptz)
RETURNS boolean
LANGUAGE sql SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    WITH closed AS (
        DELETE FROM wecan.pending_registrations p
        USING wecan.registration_tokens t
        WHERE p.id = draft_id AND t.id = credential_id AND t.pending_registration_id = p.id
          AND p.verified_at <= t.issued_at AND t.revoked_at IS NULL
          AND t.issued_at <= checked_at AND t.expires_at > checked_at AND p.expires_at > checked_at
          AND t.expires_at > statement_timestamp() AND p.expires_at > statement_timestamp()
        RETURNING p.id
    )
    SELECT EXISTS (SELECT FROM closed)
$$;

REVOKE ALL ON FUNCTION wecan.close_ineligible_registration(uuid, uuid, timestamptz) FROM PUBLIC;
COMMIT;

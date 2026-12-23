BEGIN;
SET LOCAL lock_timeout = '5s';

-- Consent decisions on a draft, replaced as a set by the consent step and copied into user_consents when the
-- account is created. Times come from the database clock. Deleting the draft removes its decisions.
CREATE TABLE wecan.pending_registration_consents (
    pending_registration_id uuid NOT NULL REFERENCES wecan.pending_registrations ON DELETE CASCADE,
    consent_document_id uuid NOT NULL REFERENCES wecan.consent_documents ON DELETE RESTRICT,
    action smallint NOT NULL CHECK (action BETWEEN 1 AND 3),
    recorded_at timestamptz NOT NULL,
    PRIMARY KEY (pending_registration_id, consent_document_id)
);
CREATE INDEX pending_registration_consents_document_idx
    ON wecan.pending_registration_consents(consent_document_id);

-- Every published registration document version, flagged when a newer material version replaces it. The rule
-- matches check_new_registration (migration 004): a newer non-material version does not invalidate a decision.
-- Scheduled versions and other policies stay hidden, as in current_registration_documents.
CREATE VIEW wecan.registration_document_versions WITH (security_barrier = true) AS
SELECT d.id, d.document_type, d.version,
       EXISTS (
           SELECT FROM wecan.consent_documents newer
           WHERE newer.document_type = d.document_type AND newer.is_material
             AND newer.published_at > d.published_at AND newer.published_at <= statement_timestamp()
       ) AS superseded
FROM wecan.consent_documents d
WHERE d.document_type IN ('terms', 'privacy', 'marketing') AND d.published_at <= statement_timestamp();
COMMIT;

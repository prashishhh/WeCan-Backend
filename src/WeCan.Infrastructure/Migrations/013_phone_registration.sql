-- Phone registration for step 3B. Drafts and accounts already allow phone numbers (migrations 002 and 003); this adds
-- the delivery channel to replayed sends, so a retried phone start answers "whatsapp" like the first response.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- Nullable so binaries from before this migration keep writing during the rollout. A completed record without a
-- channel came from one of them, and they only sent email. 1 = email, 2 = WhatsApp.
ALTER TABLE wecan.registration_idempotency
    ADD COLUMN delivery_channel smallint CHECK (delivery_channel IN (1, 2)),
    ADD CHECK (delivery_channel IS NULL OR registration_id IS NOT NULL);
COMMIT;

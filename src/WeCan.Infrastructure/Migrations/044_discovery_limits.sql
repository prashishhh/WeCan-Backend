-- An activity lasts at most 7 days (decision C39). It was 14 before Discovery opened, so no plan of a real person is
-- longer. If one is, this migration stops without a change, and an operator shortens the plan together with its host.
BEGIN;
SET LOCAL lock_timeout = '5s';

ALTER TABLE wecan.activities ADD CONSTRAINT activities_duration_check CHECK (ends_at <= starts_at + interval '7 days');

COMMIT;

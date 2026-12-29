-- Opportunities for the page of the app (decision C57): a draft is saved once however often the app sends it.
BEGIN;
SET LOCAL lock_timeout = '5s';

-- client_id: given by the app, the same for every attempt to save one draft. Older rows and apps have none.
ALTER TABLE wecan.opportunities ADD COLUMN client_id uuid;
CREATE UNIQUE INDEX opportunities_client ON wecan.opportunities (publisher_id, client_id) WHERE client_id IS NOT NULL;

COMMIT;

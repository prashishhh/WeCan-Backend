-- Changing an account's names after registration (step 5C, registration requirements section 3).
--
-- The display name may change once every 14 days and the username once every 30 days. Each column records the last
-- successful change; it is empty until the first one, because a cooldown never starts at registration. A username
-- given up in a rename is held in username_holds for 30 days, separately from the 90-day hold after deletion.
BEGIN;
SET LOCAL lock_timeout = '5s';

ALTER TABLE wecan.users ADD COLUMN username_changed_at timestamptz;
ALTER TABLE wecan.user_profiles ADD COLUMN display_name_changed_at timestamptz;

COMMIT;

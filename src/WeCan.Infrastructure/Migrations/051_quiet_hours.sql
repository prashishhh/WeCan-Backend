-- Quiet hours for alerts on the phone, and finding a person by their exact username (corrections of Module 2, step 8,
-- findings R11 and R12, decisions C44 and C45).
BEGIN;
SET LOCAL lock_timeout = '5s';

-- Off until the person switches them on. The times are read on the clock of quiet_zone, a name of the IANA list, and may
-- go past midnight. They stay stored while the hours are off, so switching them on again is one tap.
ALTER TABLE wecan.notification_settings
    ADD COLUMN quiet_is_on boolean NOT NULL DEFAULT false,
    ADD COLUMN quiet_from time,
    ADD COLUMN quiet_until time,
    ADD COLUMN quiet_zone text CHECK (length(quiet_zone) BETWEEN 1 AND 64),
    ADD CONSTRAINT notification_settings_quiet CHECK (
        num_nonnulls(quiet_from, quiet_until, quiet_zone) IN (0, 3) AND (quiet_from <> quiet_until) IS NOT FALSE),
    ADD CONSTRAINT notification_settings_quiet_on CHECK (NOT quiet_is_on OR quiet_from IS NOT NULL);

-- An alert that came during quiet hours. It is never sent itself: when the hours end, the phone gets one alert for
-- everything that is still unread. next_at is then the end of the quiet hours.
ALTER TABLE wecan.phone_alerts ADD COLUMN is_held boolean NOT NULL DEFAULT false;
CREATE INDEX phone_alerts_held_idx ON wecan.phone_alerts(next_at) WHERE is_held;

-- When a plan starts, for the role of the notifications, which reads no plan. Null for anything that is no plan.
CREATE FUNCTION wecan.plan_start(plan uuid)
RETURNS timestamptz
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT coalesce((SELECT starts_at FROM wecan.activities WHERE id = plan),
                    (SELECT starts_at FROM wecan.events WHERE id = plan))
$$;
REVOKE ALL ON FUNCTION wecan.plan_start(uuid) FROM PUBLIC;

-- Who has this exact username, asked by one person. Somebody they may not see gives the same nothing as a name that
-- nobody has, so the asking role cannot tell the two apart either.
CREATE FUNCTION wecan.person_by_username(viewer uuid, name text)
RETURNS uuid
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
AS $$
    SELECT u.id FROM wecan.users u
    WHERE u.normalized_username = upper(name) AND wecan.can_discover(viewer, u.id)
$$;
REVOKE ALL ON FUNCTION wecan.person_by_username(uuid, text) FROM PUBLIC;

COMMIT;

-- Least-privilege role for the notification list and the service that fills it from the outbox (step D3). Its connection
-- string is ConnectionStrings:WeCanNotifications. Shared by the test cluster and the local database. Production grants
-- must match. Review every change here as a security change.
--
-- It turns events into notifications, lists them and marks them as read. It cannot add an event, so it cannot invent
-- something that never happened, and it reads no record a notification refers to. The feature that owns the record names it.
CREATE ROLE wecan_notifications LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_notifications;

GRANT EXECUTE ON FUNCTION wecan.can_use_discovery(uuid) TO wecan_notifications;
GRANT EXECUTE ON FUNCTION wecan.may_interact(uuid, uuid) TO wecan_notifications;

GRANT SELECT, DELETE ON wecan.outbox_events TO wecan_notifications;
GRANT SELECT, INSERT, DELETE, UPDATE (read_at) ON wecan.notifications TO wecan_notifications;
GRANT SELECT (user_id, display_name) ON wecan.user_profiles TO wecan_notifications;

-- The photo of the person who caused a notification: approved ones only, and only while the reader may find them.
GRANT EXECUTE ON FUNCTION wecan.can_discover(uuid, uuid) TO wecan_notifications;
GRANT EXECUTE ON FUNCTION wecan.main_photo(uuid) TO wecan_notifications;
GRANT SELECT ON wecan.shown_photos TO wecan_notifications;

-- Tells the phones that are connected to read their new notifications (step D4).
GRANT EXECUTE ON FUNCTION wecan.signal_live(text, uuid, uuid[]) TO wecan_notifications;

-- What staff decided about a person, for that person to read (step D10).
GRANT SELECT ON wecan.account_notices TO wecan_notifications;

-- Alerts on the phone (step D15). It learns whether a sign-in still counts, and never reads a session.
GRANT EXECUTE ON FUNCTION wecan.is_signed_in(uuid, uuid, timestamptz, interval) TO wecan_notifications;
GRANT SELECT, INSERT, UPDATE ON wecan.notification_settings TO wecan_notifications;
GRANT SELECT, INSERT, DELETE, UPDATE (session_id, registration_id, language, registered_at)
    ON wecan.push_devices TO wecan_notifications;
GRANT SELECT, INSERT, DELETE, UPDATE (attempts, next_at, is_held) ON wecan.phone_alerts TO wecan_notifications;

-- Quiet hours (corrections, step 8). It learns when a plan starts, and reads no plan.
GRANT EXECUTE ON FUNCTION wecan.plan_start(uuid) TO wecan_notifications;

-- A chat that somebody silenced (decision C55). It learns yes or no, and reads no chat.
GRANT EXECUTE ON FUNCTION wecan.has_muted_chat(uuid, uuid) TO wecan_notifications;

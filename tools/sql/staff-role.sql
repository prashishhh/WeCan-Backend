-- Least-privilege role for staff accounts and staff sign-in (step D10). Its connection string is
-- ConnectionStrings:WeCanStaff. Shared by the test cluster and the local database. Production grants must match. Review
-- every change here as a security change.
--
-- It invites, signs in and closes staff, and adds to the record of staff actions without reading or changing it. Of the
-- app's accounts it reads only the username, to link a staff member to their own account. It reaches no report, no
-- profile and no chat: the review work runs on a role of its own.
CREATE ROLE wecan_staff LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_staff;

GRANT SELECT,
      INSERT (id, email, normalized_email, name, role, app_user_id, has_no_app_account, created_at),
      UPDATE (status, password_hash, authenticator_secret, authenticator_step, set_up_at, closed_at)
    ON wecan.staff_accounts TO wecan_staff;
GRANT SELECT, INSERT, DELETE, UPDATE (authenticator_secret, ended_at) ON wecan.staff_invitations TO wecan_staff;
GRANT SELECT, INSERT, DELETE, UPDATE (last_used_at, confirmed_at, ended_at) ON wecan.staff_sessions TO wecan_staff;
GRANT INSERT (id, staff_id, kind, subject_staff_id, reason, created_at) ON wecan.staff_actions TO wecan_staff;
GRANT SELECT (id, status, username, normalized_username) ON wecan.users TO wecan_staff;

-- The alerts by email. The function answers with addresses and counts, and never says what a case is about.
GRANT EXECUTE ON FUNCTION wecan.claim_staff_alerts(timestamptz, interval, interval, interval) TO wecan_staff;

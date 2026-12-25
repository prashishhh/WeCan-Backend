-- Least-privilege role for changing an account's display name and username after registration (step 5C). Its
-- connection string is ConnectionStrings:WeCanAccountNames. Shared by the test cluster and the local database.
-- Production grants must match. Review every change here as a security change.
--
-- It reads the names and status of accounts, changes the two names of an active account within their cooldowns, and
-- holds a username given up in a rename. It cannot read password hashes, contacts, full names, birth dates or
-- consent history, create or delete accounts, start or end sessions, or read security events.
CREATE ROLE wecan_account_names LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_account_names;

-- The account's status and username, and whether another account already uses a name. issuer is read because the
-- legacy name copy (migration 004's mirror_legacy_profile trigger) is kept only for accounts with an outside issuer.
GRANT SELECT (id, status, issuer, username, normalized_username, username_changed_at)
    ON wecan.users TO wecan_account_names;
-- A rename changes both spellings and the concurrency stamp. display_name is the legacy copy that the profile trigger
-- keeps equal to the profile; the mirror_legacy_account trigger refuses any other value.
GRANT UPDATE (username, normalized_username, username_changed_at, concurrency_stamp, display_name)
    ON wecan.users TO wecan_account_names;

-- The public display name only; the full name and birth date stay unreadable.
GRANT SELECT (user_id, display_name, display_name_changed_at),
      UPDATE (display_name, display_name_changed_at)
    ON wecan.user_profiles TO wecan_account_names;

-- Held names: checked before a rename, and the name given up is held for 30 days. Holds are never removed here.
GRANT SELECT (username, release_at),
      INSERT (username, release_at),
      UPDATE (release_at)
    ON wecan.username_holds TO wecan_account_names;

-- Each change is recorded without either name.
GRANT INSERT (id, user_id, event_type, created_at) ON wecan.user_security_events TO wecan_account_names;

-- Whether staff required a new name, and which names they refused. Only staff add a requirement.
GRANT SELECT (user_id, name_kind, refused_name, required_at, met_at), UPDATE (met_at)
    ON wecan.name_requirements TO wecan_account_names;

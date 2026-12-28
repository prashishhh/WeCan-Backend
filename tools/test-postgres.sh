#!/usr/bin/env bash
# Start a private Unix-socket-only cluster. Never use a developer database.
set -euo pipefail
cd "$(dirname "$0")/.."
. tools/postgres-tools.sh
use_postgres_tools
require_postgres_16
cluster=$(mktemp -d /tmp/wecan-pg.XXXXXXXX)
cleanup() {
    if [[ -f "$cluster/data/postmaster.pid" ]]; then
        pg_ctl -D "$cluster/data" -m immediate -w stop || return 1
    fi
    rm -rf "$cluster"
}
trap cleanup EXIT
unset PGHOSTADDR PGSERVICE PGSERVICEFILE PGOPTIONS
initdb -U wecan_owner --auth-local=trust --auth-host=reject --no-locale -E UTF8 -D "$cluster/data" >/dev/null
# Many test hosts run in parallel, each with one small pool per database role, so the connection count grows with
# every new role. 400 ran out (53300) under the full suite; 800 leaves room for more roles.
pg_ctl -D "$cluster/data" -l "$cluster/log" -o "-k $cluster -h '' -p 5432 -c max_connections=800" -w start
sql=(psql -X -v ON_ERROR_STOP=1 -h "$cluster" -p 5432 -U wecan_owner -d postgres)
for migration in src/WeCan.Infrastructure/Migrations/*.sql; do
    "${sql[@]}" -f "$migration"
    if [[ "$migration" == */001_users.sql ]]; then
        "${sql[@]}" -f tests/WeCan.Api.IntegrationTests/legacy.sql
    fi
done
"${sql[@]}" -f tests/WeCan.Api.IntegrationTests/fixtures.sql
"${sql[@]}" -f tools/sql/registration-role.sql
"${sql[@]}" -f tools/sql/accounts-role.sql
"${sql[@]}" -f tools/sql/cleanup-role.sql
"${sql[@]}" -f tools/sql/limits-role.sql
"${sql[@]}" -f tools/sql/tokens-role.sql
"${sql[@]}" -f tools/sql/signin-role.sql
"${sql[@]}" -f tools/sql/sessions-role.sql
"${sql[@]}" -f tools/sql/password-reset-role.sql
"${sql[@]}" -f tools/sql/external-signin-role.sql
"${sql[@]}" -f tools/sql/provider-links-role.sql
"${sql[@]}" -f tools/sql/account-deletion-role.sql
"${sql[@]}" -f tools/sql/account-names-role.sql
"${sql[@]}" -f tools/sql/discovery-profile-role.sql
"${sql[@]}" -f tools/sql/safety-role.sql
"${sql[@]}" -f tools/sql/discovery-role.sql
"${sql[@]}" -f tools/sql/connections-role.sql
"${sql[@]}" -f tools/sql/chat-role.sql
"${sql[@]}" -f tools/sql/notifications-role.sql
"${sql[@]}" -f tools/sql/staff-role.sql
"${sql[@]}" -f tools/sql/moderation-role.sql
"${sql[@]}" -f tools/sql/photos-role.sql
"${sql[@]}" -f tools/sql/people-role.sql
"${sql[@]}" -f tools/sql/now-role.sql
"${sql[@]}" -f tools/sql/activities-role.sql
"${sql[@]}" -f tools/sql/communities-role.sql
"${sql[@]}" -f tools/sql/events-role.sql
"${sql[@]}" -f tools/sql/places-role.sql
"${sql[@]}" -f tools/sql/opportunities-role.sql
"${sql[@]}" -f tools/sql/band-role.sql
"${sql[@]}" -f tests/WeCan.Api.IntegrationTests/registration_checks.sql
# A copy without any staff account, because the first manager can only be created while there is no other one.
"${sql[@]}" -c "CREATE DATABASE first_manager TEMPLATE postgres"
export WECAN_TEST_FIRST_MANAGER="Host=$cluster;Port=5432;Database=first_manager;Username=wecan_staff"
export WECAN_TEST_BLOCKLIST="$cluster/synthetic-blocklist"
echo "b8aa17dd522d30482899e1e3e808762d18a125fb69fbf5b84c196ada883344c9" > "$WECAN_TEST_BLOCKLIST"
export WECAN_TEST_WRITER="Host=$cluster;Port=5432;Database=postgres;Username=wecan_writer"
export WECAN_TEST_REGISTRATION="Host=$cluster;Port=5432;Database=postgres;Username=wecan_registration"
export WECAN_TEST_LIMITS="Host=$cluster;Port=5432;Database=postgres;Username=wecan_limits"
export WECAN_TEST_CLEANUP="Host=$cluster;Port=5432;Database=postgres;Username=wecan_cleanup"
# Entity Framework keeps a pool of its own for each test host and does not close it with the host. Idle connections
# are therefore closed at once, or a run of the whole suite reaches the limit above.
idle="Connection Idle Lifetime=5;Connection Pruning Interval=1"
export WECAN_TEST_TOKENS="Host=$cluster;Port=5432;Database=postgres;Username=wecan_tokens;$idle"
export WECAN_TEST_SESSIONS="Host=$cluster;Port=5432;Database=postgres;Username=wecan_sessions"
export WECAN_TEST_SIGNIN="Host=$cluster;Port=5432;Database=postgres;Username=wecan_signin"
export WECAN_TEST_PASSWORD_RESET="Host=$cluster;Port=5432;Database=postgres;Username=wecan_password_reset"
export WECAN_TEST_EXTERNAL_SIGNIN="Host=$cluster;Port=5432;Database=postgres;Username=wecan_external_signin"
export WECAN_TEST_PROVIDER_LINKS="Host=$cluster;Port=5432;Database=postgres;Username=wecan_provider_links"
export WECAN_TEST_ACCOUNT_DELETION="Host=$cluster;Port=5432;Database=postgres;Username=wecan_account_deletion"
export WECAN_TEST_ACCOUNT_NAMES="Host=$cluster;Port=5432;Database=postgres;Username=wecan_account_names"
export WECAN_TEST_DISCOVERY_PROFILE="Host=$cluster;Port=5432;Database=postgres;Username=wecan_discovery_profile"
export WECAN_TEST_SAFETY="Host=$cluster;Port=5432;Database=postgres;Username=wecan_safety"
export WECAN_TEST_DISCOVERY="Host=$cluster;Port=5432;Database=postgres;Username=wecan_discovery"
export WECAN_TEST_CHAT="Host=$cluster;Port=5432;Database=postgres;Username=wecan_chat"
export WECAN_TEST_CONNECTIONS="Host=$cluster;Port=5432;Database=postgres;Username=wecan_connections"
export WECAN_TEST_NOTIFICATIONS="Host=$cluster;Port=5432;Database=postgres;Username=wecan_notifications"
export WECAN_TEST_MODERATION="Host=$cluster;Port=5432;Database=postgres;Username=wecan_moderation"
export WECAN_TEST_PHOTOS="Host=$cluster;Port=5432;Database=postgres;Username=wecan_photos"
export WECAN_TEST_PEOPLE="Host=$cluster;Port=5432;Database=postgres;Username=wecan_people"
export WECAN_TEST_NOW="Host=$cluster;Port=5432;Database=postgres;Username=wecan_now"
export WECAN_TEST_ACTIVITIES="Host=$cluster;Port=5432;Database=postgres;Username=wecan_activities"
export WECAN_TEST_COMMUNITIES="Host=$cluster;Port=5432;Database=postgres;Username=wecan_communities"
export WECAN_TEST_EVENTS="Host=$cluster;Port=5432;Database=postgres;Username=wecan_events"
export WECAN_TEST_PLACES="Host=$cluster;Port=5432;Database=postgres;Username=wecan_places"
export WECAN_TEST_OPPORTUNITIES="Host=$cluster;Port=5432;Database=postgres;Username=wecan_opportunities"
export WECAN_TEST_BAND="Host=$cluster;Port=5432;Database=postgres;Username=wecan_band"
export WECAN_TEST_STAFF="Host=$cluster;Port=5432;Database=postgres;Username=wecan_staff"
export WECAN_TEST_TOKEN_CLIENTS="Host=$cluster;Port=5432;Database=postgres;Username=wecan_token_clients;$idle"
export WECAN_TEST_ACCOUNTS="Host=$cluster;Port=5432;Database=postgres;Username=wecan_accounts"
# Owner access lets tests publish a new document version. Use it only to arrange data, never as the app.
export WECAN_TEST_OWNER="Host=$cluster;Port=5432;Database=postgres;Username=wecan_owner"
export WECAN_TEST_DATABASE="Host=$cluster;Port=5432;Database=postgres;Username=wecan_reader"
# The full check runs parts of the API tests side by side, and names their project here.
dotnet test "${WECAN_TEST_TARGET:-WeCan.slnx}" -c Release --no-build "$@"

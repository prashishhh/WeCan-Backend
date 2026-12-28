#!/usr/bin/env bash
# Manages a private PostgreSQL cluster for local development.
#
# The cluster lives in .local/postgres inside the repository, listens only on a Unix socket in that folder
# (no TCP port) and is separate from any other PostgreSQL server on the machine. It holds no real data.
#
# Usage: bash tools/local-db.sh setup | start | stop | status | reset
set -euo pipefail
cd "$(dirname "$0")/.."
. tools/postgres-tools.sh

root="$PWD/.local/postgres"
data="$root/data"
database="wecan_dev"
blocklist="$PWD/.local/password-blocklist.txt"
keys="$PWD/.local/token-keys"

sql() {
    psql -X -q -v ON_ERROR_STOP=1 -h "$root" -p 5432 -U wecan_owner "$@"
}

is_running() {
    [[ -f "$data/postmaster.pid" ]] && pg_ctl -D "$data" status >/dev/null 2>&1
}

start() {
    if is_running; then
        return
    fi
    if [[ ! -f "$data/PG_VERSION" ]]; then
        echo "There is no local database yet. Create it with 'setup'." >&2
        exit 1
    fi
    local created tools
    created=$(<"$data/PG_VERSION")
    tools=$(pg_ctl --version | sed 's/^[^0-9]*\([0-9]*\).*/\1/')
    if [[ $created != "$tools" ]]; then
        echo "The local database was created by PostgreSQL $created, and pg_config belongs to PostgreSQL $tools." >&2
        echo "Nothing was changed. Put pg_config of PostgreSQL $created first on PATH to use it, or run 'reset' to" >&2
        echo "delete it with everything in it and create a new one." >&2
        exit 1
    fi
    pg_ctl -D "$data" -l "$root/server.log" -o "-k '$root' -h '' -p 5432" -w start >/dev/null
    echo "Local database started."
}

stop() {
    if is_running; then
        pg_ctl -D "$data" -m fast -w stop >/dev/null
        echo "Local database stopped."
    fi
}

# Adds a KEY=value line to .env only when the key is missing. Existing values are never read or changed.
ensure_env() {
    local key="$1" value="$2"
    touch .env
    chmod 600 .env
    # Editors often omit the final newline. Without one the new line would join the last value.
    if [[ -s .env && -n "$(tail -c 1 .env)" ]]; then
        printf '\n' >> .env
    fi
    if ! grep -q "^${key}=" .env; then
        printf '%s=%s\n' "$key" "$value" >> .env
        echo "Added $key to .env."
    fi
}

setup() {
    if [[ -d "$data" ]]; then
        echo "The local database already exists. Use 'start', or 'reset' to recreate it." >&2
        exit 1
    fi
    mkdir -p "$root"
    chmod 700 "$root"
    initdb -U wecan_owner --auth-local=trust --auth-host=reject --no-locale -E UTF8 -D "$data" >/dev/null
    start
    sql -d postgres -c "CREATE DATABASE $database"
    for migration in src/WeCan.Infrastructure/Migrations/*.sql; do
        sql -d "$database" -f "$migration"
        echo "Applied $(basename "$migration")."
    done
    # Same least-privilege roles the API uses in tests. Trust login works only through the private socket.
    sql -d "$database" <<'SQL'
CREATE ROLE wecan_reader LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_reader;
GRANT SELECT (id, issuer, subject, status, is_suspended) ON wecan.users TO wecan_reader;
GRANT SELECT (user_id, display_name) ON wecan.user_profiles TO wecan_reader;
SQL
    sql -d "$database" -f tools/sql/registration-role.sql
    sql -d "$database" -f tools/sql/accounts-role.sql
    sql -d "$database" -f tools/sql/cleanup-role.sql
    sql -d "$database" -f tools/sql/limits-role.sql
    sql -d "$database" -f tools/sql/tokens-role.sql
    sql -d "$database" -f tools/sql/signin-role.sql
    sql -d "$database" -f tools/sql/sessions-role.sql
    sql -d "$database" -f tools/sql/password-reset-role.sql
    sql -d "$database" -f tools/sql/external-signin-role.sql
    sql -d "$database" -f tools/sql/provider-links-role.sql
    sql -d "$database" -f tools/sql/account-deletion-role.sql
    sql -d "$database" -f tools/sql/account-names-role.sql
    sql -d "$database" -f tools/sql/discovery-profile-role.sql
    sql -d "$database" -f tools/sql/safety-role.sql
    sql -d "$database" -f tools/sql/discovery-role.sql
    sql -d "$database" -f tools/sql/connections-role.sql
    sql -d "$database" -f tools/sql/chat-role.sql
    sql -d "$database" -f tools/sql/notifications-role.sql
    sql -d "$database" -f tools/sql/staff-role.sql
    sql -d "$database" -f tools/sql/moderation-role.sql
    sql -d "$database" -f tools/sql/photos-role.sql
    sql -d "$database" -f tools/sql/people-role.sql
    sql -d "$database" -f tools/sql/now-role.sql
    sql -d "$database" -f tools/sql/activities-role.sql
    sql -d "$database" -f tools/sql/communities-role.sql
    sql -d "$database" -f tools/sql/events-role.sql
    sql -d "$database" -f tools/sql/places-role.sql
    sql -d "$database" -f tools/sql/opportunities-role.sql
    sql -d "$database" -f tools/sql/band-role.sql
    seed_documents
    write_blocklist
    write_token_keys
    ensure_env ConnectionStrings__WeCan "Host=$root;Port=5432;Database=$database;Username=wecan_reader"
    ensure_env ConnectionStrings__WeCanRegistration "Host=$root;Port=5432;Database=$database;Username=wecan_registration"
    ensure_env ConnectionStrings__WeCanAccounts "Host=$root;Port=5432;Database=$database;Username=wecan_accounts"
    ensure_env ConnectionStrings__WeCanCleanup "Host=$root;Port=5432;Database=$database;Username=wecan_cleanup"
    ensure_env ConnectionStrings__WeCanLimits "Host=$root;Port=5432;Database=$database;Username=wecan_limits"
    ensure_env ConnectionStrings__WeCanTokens "Host=$root;Port=5432;Database=$database;Username=wecan_tokens"
    ensure_env ConnectionStrings__WeCanTokenClients "Host=$root;Port=5432;Database=$database;Username=wecan_token_clients"
    ensure_env ConnectionStrings__WeCanSessions "Host=$root;Port=5432;Database=$database;Username=wecan_sessions"
    ensure_env ConnectionStrings__WeCanSignIn "Host=$root;Port=5432;Database=$database;Username=wecan_signin"
    ensure_env ConnectionStrings__WeCanPasswordReset "Host=$root;Port=5432;Database=$database;Username=wecan_password_reset"
    ensure_env ConnectionStrings__WeCanExternalSignIn "Host=$root;Port=5432;Database=$database;Username=wecan_external_signin"
    ensure_env ConnectionStrings__WeCanProviderLinks "Host=$root;Port=5432;Database=$database;Username=wecan_provider_links"
    ensure_env ConnectionStrings__WeCanAccountDeletion "Host=$root;Port=5432;Database=$database;Username=wecan_account_deletion"
    ensure_env ConnectionStrings__WeCanAccountNames "Host=$root;Port=5432;Database=$database;Username=wecan_account_names"
    ensure_env ConnectionStrings__WeCanDiscoveryProfile "Host=$root;Port=5432;Database=$database;Username=wecan_discovery_profile"
    ensure_env ConnectionStrings__WeCanSafety "Host=$root;Port=5432;Database=$database;Username=wecan_safety"
    ensure_env ConnectionStrings__WeCanDiscovery "Host=$root;Port=5432;Database=$database;Username=wecan_discovery"
    ensure_env ConnectionStrings__WeCanConnections "Host=$root;Port=5432;Database=$database;Username=wecan_connections"
    ensure_env ConnectionStrings__WeCanChat "Host=$root;Port=5432;Database=$database;Username=wecan_chat"
    ensure_env ConnectionStrings__WeCanNotifications "Host=$root;Port=5432;Database=$database;Username=wecan_notifications"
    ensure_env ConnectionStrings__WeCanStaff "Host=$root;Port=5432;Database=$database;Username=wecan_staff"
    ensure_env ConnectionStrings__WeCanModeration "Host=$root;Port=5432;Database=$database;Username=wecan_moderation"
    ensure_env ConnectionStrings__WeCanPhotos "Host=$root;Port=5432;Database=$database;Username=wecan_photos"
    ensure_env ConnectionStrings__WeCanPeople "Host=$root;Port=5432;Database=$database;Username=wecan_people"
    ensure_env ConnectionStrings__WeCanNow "Host=$root;Port=5432;Database=$database;Username=wecan_now"
    ensure_env ConnectionStrings__WeCanActivities "Host=$root;Port=5432;Database=$database;Username=wecan_activities"
    ensure_env ConnectionStrings__WeCanCommunities "Host=$root;Port=5432;Database=$database;Username=wecan_communities"
    ensure_env ConnectionStrings__WeCanEvents "Host=$root;Port=5432;Database=$database;Username=wecan_events"
    ensure_env ConnectionStrings__WeCanPlaces "Host=$root;Port=5432;Database=$database;Username=wecan_places"
    ensure_env ConnectionStrings__WeCanOpportunities "Host=$root;Port=5432;Database=$database;Username=wecan_opportunities"
    ensure_env ConnectionStrings__WeCanBand "Host=$root;Port=5432;Database=$database;Username=wecan_band"
    ensure_env PhotoStorage__Folder "$PWD/.local/photos"
    ensure_env Staff__DashboardUrl "http://localhost:3000"
    ensure_env Identity__PasswordBlocklistPath "$blocklist"
    ensure_env TokenServer__Enabled "true"
    ensure_env TokenServer__Issuer "http://127.0.0.1:5080/"
    ensure_env TokenServer__RedirectUris "com.wecan.app:/oauth/callback"
    ensure_env TokenServer__SigningKeyPath "$keys/signing.pem"
    ensure_env TokenServer__EncryptionKeyPath "$keys/encryption.pem"
    ensure_env Authentication__Authority "https://identity.example.invalid"
    ensure_env Authentication__Audience "wecan-local"
    if ! grep -q "^Registration__VerificationKey=." .env; then
        remove_empty_env_key Registration__VerificationKey
        ensure_env Registration__VerificationKey "$(openssl rand -base64 32)"
    fi
    echo "Local database is ready: $database in $root"
}

# Publishes placeholder terms, privacy, marketing, discovery and band documents so each consent can be tried locally.
# The URLs are not real policies. Production documents are published by an operator, never by this script.
seed_documents() {
    sql -d "$database" <<'SQL'
INSERT INTO wecan.consent_documents (id, document_type, version, document_url, published_at, is_material)
VALUES (gen_random_uuid(), 'terms', 'dev-1', 'https://example.invalid/terms', now(), true),
       (gen_random_uuid(), 'privacy', 'dev-1', 'https://example.invalid/privacy', now(), true),
       (gen_random_uuid(), 'marketing', 'dev-1', 'https://example.invalid/marketing', now(), false),
       (gen_random_uuid(), 'discovery', 'dev-1', 'https://example.invalid/discovery', now(), true),
       (gen_random_uuid(), 'health_data', 'dev-1', 'https://example.invalid/health-data', now(), true),
       (gen_random_uuid(), 'band_collection', 'dev-1', 'https://example.invalid/band-collection', now(), true);
SQL
    echo "Published placeholder terms, privacy, marketing, discovery and band documents."
}

# Writes a small development blocklist: SHA-256 digests of a few well-known passwords, one per line.
# It only shows how screening behaves. Production uses an approved list supplied by an operator.
write_blocklist() {
    local value
    : > "$blocklist"
    chmod 600 "$blocklist"
    for value in "password1234567" "123456789012345" "passwordpassword" "qwertyuiopasdfghjkl" \
        "iloveyouiloveyou" "correct horse battery staple" "letmeinletmeinletmein" "wecanwecanwecan"; do
        printf '%s' "$value" | openssl dgst -sha256 -r | cut -d' ' -f1 >> "$blocklist"
    done
    echo "Wrote the development password blocklist."
}

# Creates the development signing and encryption keys for the token server, once. They are private to this machine,
# never committed, and never used outside Development. Production keys come from a managed key store.
write_token_keys() {
    mkdir -p "$keys"
    chmod 700 "$keys"
    local name
    for name in signing encryption; do
        if [[ ! -f "$keys/$name.pem" ]]; then
            (umask 077 && openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:3072 -out "$keys/$name.pem" 2>/dev/null)
        fi
    done
    echo "Development token keys are in $keys."
}

# Removes an empty KEY= line from .env without touching any other line.
remove_empty_env_key() {
    local key="$1" kept
    kept="$(grep -v "^${key}=$" .env || true)"
    printf '%s\n' "$kept" > .env
}

reset() {
    stop
    rm -rf "$root"
    setup
}

use_postgres_tools
# Checked before "reset" deletes anything.
case "${1:-}" in setup | reset) require_postgres_16 ;; esac
case "${1:-}" in
    setup) setup ;;
    start) start ;;
    stop) stop ;;
    reset) reset ;;
    status) if is_running; then echo "Local database is running."; else echo "Local database is stopped."; fi ;;
    *) echo "Usage: bash tools/local-db.sh setup | start | stop | status | reset" >&2; exit 2 ;;
esac

#!/usr/bin/env bash
# Manages a private PostgreSQL cluster for local development.
#
# The cluster lives in .local/postgres inside the repository, listens only on a Unix socket in that folder
# (no TCP port) and is separate from any other PostgreSQL server on the machine. It holds no real data.
#
# Usage: bash tools/local-db.sh setup | start | stop | status | reset
set -euo pipefail
cd "$(dirname "$0")/.."

root="$PWD/.local/postgres"
data="$root/data"
database="wecan_dev"

require_tools() {
    if ! command -v pg_config >/dev/null 2>&1; then
        echo "PostgreSQL server tools were not found. Install them with 'brew install postgresql@16'" >&2
        echo "or Postgres.app, and make sure pg_config is on PATH." >&2
        exit 1
    fi
    PATH="$(pg_config --bindir):$PATH"
    export PATH
}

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

CREATE ROLE wecan_registration LOGIN;
GRANT USAGE ON SCHEMA wecan TO wecan_registration;
GRANT INSERT ON wecan.pending_registrations, wecan.verification_challenges, wecan.verification_sends
    TO wecan_registration;
GRANT SELECT (destination_key, sent_at) ON wecan.verification_sends TO wecan_registration;
SQL
    ensure_env ConnectionStrings__WeCan "Host=$root;Port=5432;Database=$database;Username=wecan_reader"
    ensure_env ConnectionStrings__WeCanRegistration "Host=$root;Port=5432;Database=$database;Username=wecan_registration"
    ensure_env Authentication__Authority "https://identity.example.invalid"
    ensure_env Authentication__Audience "wecan-local"
    if ! grep -q "^Registration__VerificationKey=." .env; then
        remove_empty_env_key Registration__VerificationKey
        ensure_env Registration__VerificationKey "$(openssl rand -base64 32)"
    fi
    echo "Local database is ready: $database in $root"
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

require_tools
case "${1:-}" in
    setup) setup ;;
    start) start ;;
    stop) stop ;;
    reset) reset ;;
    status) if is_running; then echo "Local database is running."; else echo "Local database is stopped."; fi ;;
    *) echo "Usage: bash tools/local-db.sh setup | start | stop | status | reset" >&2; exit 2 ;;
esac

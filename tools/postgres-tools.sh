# Sourced by the scripts that create a database. Puts the server tools of the PostgreSQL installation that pg_config
# belongs to first on PATH, or explains what is missing. It changes no database.

postgres_help() {
    echo "Install it with 'brew install postgresql@16' or 'apt install postgresql-16', and put its pg_config first on" >&2
    echo "PATH, for example: export PATH=\"\$(brew --prefix postgresql@16)/bin:\$PATH\"" >&2
}

use_postgres_tools() {
    if ! command -v pg_config >/dev/null 2>&1; then
        echo "PostgreSQL server tools were not found." >&2
        postgres_help
        return 1
    fi
    PATH="$(pg_config --bindir):$PATH"
    export PATH
}

# The migrations are written for PostgreSQL 16 (045 fails on 14), and a test that looks for traces of a deleted account reads every table as XML.
require_postgres_16() {
    local version configured
    version=$(pg_config --version | sed 's/^PostgreSQL \([0-9]*\).*/\1/')
    if ! [[ $version =~ ^[0-9]+$ ]] || ((version < 16)); then
        echo "PostgreSQL 16 or later is needed, and $(command -v pg_config) belongs to $(pg_config --version)." >&2
        postgres_help
        return 1
    fi
    # Some packages do not record how they were built. The tests then tell.
    configured=$(pg_config --configure 2>/dev/null || true)
    if [[ -n $configured && $configured != *--with-libxml* ]]; then
        echo "$(pg_config --version) in $(pg_config --bindir) was built without XML support (--with-libxml)." >&2
        postgres_help
        return 1
    fi
}

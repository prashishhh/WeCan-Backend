#!/usr/bin/env bash
# Creates the database roles that are missing and gives every role its reviewed grants. For an operator, after the
# migrations of a release: a script in tools/sql alone stops at a role that exists already, and new features give more
# rights to roles that an earlier release created.
#
# Usage: PGHOST=... PGDATABASE=... PGUSER=<owner> bash tools/apply-roles.sh
#
# It can be run again at any time. It only adds: it takes no right away, and sets no password.
set -euo pipefail
cd "$(dirname "$0")/.."
sql=(psql -X -q -A -t -v ON_ERROR_STOP=1)
for script in tools/sql/*-role.sql; do
    statements=$(<"$script")
    while read -r role; do
        if [[ $("${sql[@]}" -c "SELECT count(*) FROM pg_roles WHERE rolname = '$role'") == 1 ]]; then
            statements=$(sed "/^CREATE ROLE $role LOGIN;\$/d" <<<"$statements")
        else
            echo "created $role"
        fi
    done < <(sed -n 's/^CREATE ROLE \([a-z_]*\) LOGIN;$/\1/p' "$script")
    # One script is applied as a whole or not at all.
    "${sql[@]}" --single-transaction -f - <<<"$statements"
done
echo "applied $(ls tools/sql/*-role.sql | wc -l) scripts"

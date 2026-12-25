#!/usr/bin/env bash
# Runs the API in Development on http://127.0.0.1:5080 with settings loaded from .env. Not for production use.
# With arguments it runs a server command instead:
# bash tools/run-local.sh create-manager --email <address> --name "<name>" (--username <username> | --no-account true)
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ ! -f .env ]]; then
    echo "Run 'bash tools/local-db.sh setup' first. It creates .env with the local database settings." >&2
    exit 1
fi
bash tools/local-db.sh start
# Reads KEY=value lines literally. The file is never executed, so values may contain ';' and spaces.
while IFS= read -r line || [[ -n "$line" ]]; do
    line="${line%$'\r'}"
    [[ -z "$line" || "$line" == \#* ]] && continue
    key="${line%%=*}"
    value="${line#*=}"
    if [[ ! "$key" =~ ^[A-Za-z_][A-Za-z0-9_]*$ || "$line" != *=* ]]; then
        echo "Skipping a malformed line in .env." >&2
        continue
    fi
    if [[ ${#value} -ge 2 && ( "$value" == \"*\" || "$value" == \'*\' ) ]]; then
        value="${value:1:${#value}-2}"
    fi
    export "$key=$value"
done < .env
export ASPNETCORE_ENVIRONMENT=Development
export ASPNETCORE_URLS=http://127.0.0.1:5080
exec dotnet run --project src/WeCan.Api --no-launch-profile -- "$@"

#!/usr/bin/env bash
# Runs the API in Development on http://127.0.0.1:5080 with settings loaded from .env. Not for production use.
# With --lan the API also accepts devices on the same Wi-Fi network, so a real phone can test the app's
# registration screens against http://<this computer's address>:5080. Sign-in stays on 127.0.0.1, because the
# token server accepts a plain HTTP issuer only on the computer itself.
set -euo pipefail
cd "$(dirname "$0")/.."
lan=false
case "${1:-}" in
    "") ;;
    --lan) lan=true ;;
    *)
        echo "Usage: bash tools/run-local.sh [--lan]" >&2
        exit 2
        ;;
esac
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
if [[ "$lan" == true ]]; then
    export ASPNETCORE_URLS=http://0.0.0.0:5080
    address=""
    if command -v ipconfig >/dev/null 2>&1; then
        address="$(ipconfig getifaddr en0 2>/dev/null || ipconfig getifaddr en1 2>/dev/null || true)"
    fi
    echo "Accepting devices on this network. Development only: stop it with Ctrl+C on public Wi-Fi."
    if [[ -n "$address" ]]; then
        echo "From a phone on the same Wi-Fi, use http://$address:5080"
    else
        echo "From a phone on the same Wi-Fi, use http://<this computer's Wi-Fi address>:5080"
    fi
else
    export ASPNETCORE_URLS=http://127.0.0.1:5080
fi
exec dotnet run --project src/WeCan.Api --no-launch-profile

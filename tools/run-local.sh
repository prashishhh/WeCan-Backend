#!/usr/bin/env bash
# Runs the API in Development with settings loaded from .env. Not for production use.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ ! -f .env ]]; then
    echo "Create .env from .env.example first." >&2
    exit 1
fi
set -a
# shellcheck disable=SC1091
. ./.env
set +a
export ASPNETCORE_ENVIRONMENT=Development
exec dotnet run --project src/WeCan.Api

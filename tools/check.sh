#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
results=$(mktemp -d)
trap 'rm -rf "$results"' EXIT
python3 tools/verify.py
gitleaks dir --redact --no-banner .
dotnet restore WeCan.slnx --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all -p:TreatWarningsAsErrors=true
dotnet format WeCan.slnx --verify-no-changes --no-restore
dotnet build WeCan.slnx -c Release --no-restore -warnaserror
bash tools/test-postgres.sh --logger trx --results-directory "$results"
python3 tools/verify.py "$results"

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

# The tests of the API share a database, so they run one after another. They are divided by the first letter of the test
# class, and every part gets a database cluster of its own and runs beside the others. The last part is whatever the
# others leave out, with the tests of the other projects, so no test can be forgotten.
prefix="FullyQualifiedName~WeCan.Api.IntegrationTests."
filters=() rest=() targets=()
for letters in "A B C" "D E F G H I J K L" "S T U"; do
    names=()
    for letter in $letters; do
        names+=("$prefix$letter")
        rest+=("FullyQualifiedName!~WeCan.Api.IntegrationTests.$letter")
    done
    filters+=("$(IFS='|'; echo "${names[*]}")")
    targets+=(tests/WeCan.Api.IntegrationTests)
done
filters+=("$(IFS='&'; echo "${rest[*]}")")
targets+=(WeCan.slnx)

running=()
for i in "${!filters[@]}"; do
    WECAN_TEST_TARGET=${targets[i]} bash tools/test-postgres.sh --filter "${filters[i]}" \
        --logger trx --results-directory "$results/$i" >"$results/$i.log" 2>&1 &
    running+=($!)
done
failed=0
for i in "${!running[@]}"; do
    wait "${running[i]}" || failed=1
    cat "$results/$i.log"
done
[[ $failed == 0 ]]
python3 tools/verify.py "$results"

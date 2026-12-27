#!/bin/sh
# Run a reviewed predecessor against the current schema, never the live database.
set -eu
old=$(git rev-parse --verify "${1:?Supply a reviewed predecessor commit}^{commit}")
git merge-base --is-ancestor "$old" HEAD
test "$old" != "$(git rev-parse HEAD)"
oldroot=$(mktemp -d)
echo "Rehearsing $old in $oldroot"
git archive "$old" | tar -x -C "$oldroot"
(
    cd "$oldroot"
    dotnet restore --locked-mode
    dotnet build --no-restore -m:3 -c Release
)
# Start a new test instance and use only its runtime connection for the old binaries.
. scripts/test-database.sh
(
    cd "$oldroot"
    dotnet test tests/Isolation --no-build -c Release --filter 'FounderOnboards|TwoVisits|SubstitutedCompany|SignedEvents'
    python tests/worker.py "$name" Release
)
# Check that rollback activity still leaves the upgraded database recoverable.
sh scripts/restore-test.sh "$name"

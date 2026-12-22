#!/usr/bin/env bash
# Runs the three library test projects side by side, already built, and fails if any of them
# fails. All of them always run, so one run reports all failures.
#
#   tests/run-lib-tests.sh [trx file name]
set -uo pipefail
cd "$(dirname "$0")/.."

trx=${1:-tests.trx}
projects=(tests/libse/LibSETests.csproj tests/libuilogic/LibUiLogicTests.csproj tests/seconv/SeConvTests.csproj)
logs=$(mktemp -d)
pids=()
trap 'rm -rf "$logs"' EXIT
# Background processes ignore Ctrl+C, so stop them here.
trap 'kill ${pids[@]+"${pids[@]}"} 2>/dev/null; exit 130' INT TERM

for i in "${!projects[@]}"; do
  dotnet test "${projects[$i]}" --no-build --logger "trx;LogFileName=$trx" > "$logs/$i.log" 2>&1 &
  pids+=($!)
done

status=0
for i in "${!projects[@]}"; do
  wait "${pids[$i]}" || status=1
  cat "$logs/$i.log"
done
exit $status

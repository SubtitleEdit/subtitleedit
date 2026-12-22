#!/usr/bin/env bash
# Runs the UI tests in several processes at once and fails if any of them fails.
#
#   tests/UI/run-parallel.sh                  build, then one process per core (at most 8)
#   tests/UI/run-parallel.sh -n 4             use 4 processes
#   tests/UI/run-parallel.sh --no-build       test what is already built
#   tests/UI/run-parallel.sh --part 2/3       only the second third of the classes (CI jobs)
#
# One process runs its tests one by one - they share an Avalonia UI thread and the static
# Se.Settings - so more processes is the only way to use more cores. The test classes are asked
# from the test program and dealt out in turn from a sorted list: a new class is always
# included, and heavy namespaces such as Features.Main spread over all processes.
set -uo pipefail
cd "$(dirname "$0")/../.."

cores=$(getconf _NPROCESSORS_ONLN 2>/dev/null || echo 4)
processes=$((cores > 8 ? 8 : cores))
part=1 parts=1 build=1
limit=${UITEST_TIMEOUT_SECONDS:-600} # a process that hangs is killed instead of blocking the run
results=${UITEST_RESULTS:-tests/UI/TestResults/parallel}

while [ $# -gt 0 ]; do
  case "$1" in
    -n) processes=$2; shift ;;
    --part) part=${2%/*}; parts=${2#*/}; shift ;;
    --no-build) build=0 ;;
    *) echo "Unknown option: $1" >&2; exit 2 ;;
  esac
  shift
done

if [ $build = 1 ]; then
  dotnet build tests/UI/UITests.csproj -v q -clp:ErrorsOnly || exit 1
fi

dll=$PWD/tests/UI/bin/Debug/net10.0/UITests.dll
mkdir -p "$results" && rm -f "$results"/*.log "$results"/*.trx || exit 1

dotnet "$dll" -list classes -noColor -noLogo > "$results/list.txt" || { cat "$results/list.txt"; exit 1; }
grep -E '^[A-Za-z_][A-Za-z0-9_.+]*$' "$results/list.txt" | LC_ALL=C sort -u |
  awk -v p="$part" -v n="$parts" '(NR - 1) % n == p - 1' > "$results/classes.txt"
count=$(grep -c . "$results/classes.txt")
if [ "$count" -eq 0 ]; then echo "No test classes found" >&2; exit 1; fi
if [ "$processes" -gt "$count" ]; then processes=$count; fi

# Fewer, cheaper garbage collections: a run allocates a lot and keeps little.
export DOTNET_GCgen0size=0x4000000

pids=()
# Background processes ignore Ctrl+C, so stop them here.
trap 'kill ${pids[@]+"${pids[@]}"} 2>/dev/null; exit 130' INT TERM
for i in $(seq 1 "$processes"); do
  args=()
  while IFS= read -r class; do args+=(-class "$class"); done \
    < <(awk -v i="$i" -v n="$processes" '(NR - 1) % n == i - 1' "$results/classes.txt")
  # perl's alarm: macOS has no timeout command
  perl -e 'alarm shift; exec @ARGV' "$limit" \
    dotnet "$dll" "${args[@]}" -noColor -noLogo -trx "$results/$i.trx" > "$results/$i.log" 2>&1 &
  pids+=($!)
done

status=0
for i in $(seq 1 "$processes"); do
  wait "${pids[$((i - 1))]}"
  code=$?
  summary=$(grep -E 'Total: [0-9]+' "$results/$i.log" | tail -1)
  echo "process $i: ${summary:-no summary}"
  if [ $code -eq 142 ]; then echo "process $i was killed after $limit s"; fi
  if [ $code -ne 0 ] || [ -z "$summary" ]; then
    status=1
    echo "--- process $i failed (exit code $code), $results/$i.log:"
    { grep -A 25 '\[FAIL\]' "$results/$i.log" || tail -40 "$results/$i.log"; } | head -200
  fi
done

grep -hoE 'Total: [0-9]+' "$results"/*.log | awk '{ n += $2 } END { print "tests run: " n }'
exit $status

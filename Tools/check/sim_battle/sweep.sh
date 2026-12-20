#!/bin/bash
# Runs every mission in several bot modes and prints the SIM summary lines.
# Usage: Tools/check/sim_battle/sweep.sh [missions...]   (default: 0 1 2 3 4)
cd "$(dirname "$0")/../../.."
Tools/check/sim_battle/run.sh --build-only >/dev/null || { echo "SIM BUILD FAILED"; exit 2; }
MISSIONS="${*:-0 1 2 3 4}"
for m in $MISSIONS; do
  for mode in both command nobot; do
    if [ "$mode" = nobot ]; then extra="-nobot -mode command -duration 1500"; elif [ "$mode" = both ]; then extra="-mode both -duration 720"; else extra="-mode command -duration 1500"; fi
    echo "=== mission $m / $mode"
    Tools/check/sim_battle/run.sh --no-build -mission "$m" $extra -maxtime 1500 2>&1 | grep -E "^SIM|EXCEPTION #|EXCEPTION in" | sed 's/^/  /'
  done
done

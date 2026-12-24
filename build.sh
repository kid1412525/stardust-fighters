#!/bin/sh
# Builds Builds/StardustFighters.app (macOS). Usage: ./build.sh          (full speed)
#                                                  LOW=1 ./build.sh    (polite: few threads, and low priority while someone is using the Mac)
cd "$(dirname "$0")" || exit 1
U=/Applications/Unity/Hub/Editor/6000.5.9f1/Unity.app/Contents/MacOS/Unity
mkdir -p Logs
PRE=""; JOBS=""
if [ -n "$LOW" ]; then
  JOBS="-job-worker-count 3"
  idle=$(ioreg -c IOHIDSystem -r -d 1 | grep -o '"HIDIdleTime" = [0-9]*' | head -1 | awk '{printf "%d",$3/1e9}')
  if [ "${idle:-0}" -gt 600 ]; then PRE="nice -n 4"; else PRE="taskpolicy -c utility nice -n 15"; fi
fi
for i in 1 2 3; do
  $PRE "$U" -batchmode -quit $JOBS -projectPath . -executeMethod Star.EditorTools.Build.${TARGET:-Mac} -logFile Logs/build.log
  rc=$?
  [ $rc -eq 139 ] || break      # first import can crash once; retry
done
grep -n "error CS\|Shader error\|\[Stardust\] build" Logs/build.log | head -40
exit $rc

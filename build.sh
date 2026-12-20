#!/bin/sh
# Builds Builds/StardustFighters.app (macOS). Usage: ./build.sh
cd "$(dirname "$0")" || exit 1
U=/Applications/Unity/Hub/Editor/6000.5.9f1/Unity.app/Contents/MacOS/Unity
mkdir -p Logs
for i in 1 2 3; do
  "$U" -batchmode -quit -projectPath . -executeMethod Star.EditorTools.Build.Mac -logFile Logs/build.log
  rc=$?
  [ $rc -eq 139 ] || break      # first import can crash once; retry
done
grep -n "error CS\|Shader error\|\[Stardust\] build" Logs/build.log | head -40
exit $rc

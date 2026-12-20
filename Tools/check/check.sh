#!/bin/bash
# Compile-check the game scripts WITHOUT the Unity editor (no licence needed).
# Uses the Roslyn compiler bundled with Unity against the engine module DLLs.
# Packages that only exist as source (Input System, URP) are replaced by Tools/check/Stubs.cs.
#
# Usage: Tools/check/check.sh [extra .cs files or dirs ...]
#   default: compiles everything under Assets/Scripts (not Assets/Editor)
set -u
cd "$(dirname "$0")/../.."
SC="/Applications/Unity/Hub/Editor/6000.5.9f1/Unity.app/Contents/Resources/Scripting"
DOTNET="$SC/DotNetSdk/dotnet"
CSC="$SC/DotNetSdk/sdk/8.0.318/Roslyn/bincore/csc.dll"
OUT="${TMPDIR:-/tmp}/fable_check_$$.dll"
RSP="${TMPDIR:-/tmp}/fable_check_$$.rsp"

{
  echo "-nologo -target:library -nostdlib -langversion:9.0 -nowarn:CS0649,CS0414,CS0169,CS0067,CS1701,CS1702 -warnaserror- -out:\"$OUT\""
  echo "-r:\"$SC/NetStandard/ref/2.1.0/netstandard.dll\""
  for d in "$SC"/Managed/UnityEngine/UnityEngine.*.dll "$SC"/Managed/UnityEngine/Unity.*.dll; do echo "-r:\"$d\""; done
  echo "\"Tools/check/Stubs.cs\""
  if [ $# -gt 0 ]; then
    for a in "$@"; do
      if [ -d "$a" ]; then find "$a" -name '*.cs' | sed 's/.*/"&"/'; else echo "\"$a\""; fi
    done
  else
    find Assets/Scripts -name '*.cs' | sed 's/.*/"&"/'
  fi
} > "$RSP"

DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 "$DOTNET" "$CSC" "@$RSP"
rc=$?
rm -f "$OUT" "$RSP"
if [ $rc -eq 0 ]; then echo "CHECK OK"; else echo "CHECK FAILED ($rc)"; fi
exit $rc

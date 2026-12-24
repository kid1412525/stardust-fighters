#!/bin/bash
# Headless battle simulation (Game + Battle + AutoTest bot + real SmallCraft/Shots) against fake UI/Fx/Audio.
# Compiles with Unity's bundled Roslyn against .NET 8 reference assemblies and a UnityEngine shim, runs on Unity's .NET 8.
# Usage: Tools/check/sim_battle/run.sh -mission 0 -mode both -duration 700 [-nobot] [-god] [-maxtime 1500] [-radio]
#        Tools/check/sim_battle/run.sh --build-only
set -u
cd "$(dirname "$0")/../../.."
SC="/Applications/Unity/Hub/Editor/6000.5.9f1/Unity.app/Contents/Resources/Scripting"
DOTNET="$SC/DotNetSdk/dotnet"
CSC="$SC/DotNetSdk/sdk/8.0.318/Roslyn/bincore/csc.dll"
REF="$(ls -d "$SC"/DotNetSdk/packs/Microsoft.NETCore.App.Ref/*/ref/net8.0 | head -1)"
RTVER="$(ls "$SC/DotNetSdk/shared/Microsoft.NETCore.App" | head -1)"
OUT="${TMPDIR:-/tmp}/stardust_sim"
mkdir -p "$OUT"
if [ "${1:-}" != "--no-build" ]; then
  RSP="$OUT/sim.rsp"
  {
    echo "-nologo -target:exe -nostdlib -langversion:9.0 -optimize+ -nowarn:CS0649,CS0414,CS0169,CS0067,CS8321 -out:\"$OUT/sim.dll\""
    for d in "$REF"/*.dll; do echo "-r:\"$d\""; done
    echo "\"Tools/check/sim_battle/UnityShim.cs\""
    echo "\"Tools/check/sim_battle/Sim.cs\""
    echo "\"Assets/Scripts/Core/Contracts.cs\""
    echo "\"Assets/Scripts/Core/Layouts.cs\""
    echo "\"Assets/Scripts/Core/WeakPoints.cs\""
    for f in Assets/Scripts/Logic/*.cs; do
      case "$f" in *AudioMan.cs|*Hands.cs) ;; *) echo "\"$f\"";; esac
    done
  } > "$RSP"
  DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 "$DOTNET" "$CSC" "@$RSP" || { echo "SIM BUILD FAILED"; exit 2; }
  cat > "$OUT/sim.runtimeconfig.json" <<EOF
{ "runtimeOptions": { "tfm": "net8.0", "framework": { "name": "Microsoft.NETCore.App", "version": "$RTVER" } } }
EOF
else
  shift
fi
[ "${1:-}" = "--build-only" ] && { echo "SIM BUILD OK"; exit 0; }
DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 "$DOTNET" exec --runtimeconfig "$OUT/sim.runtimeconfig.json" "$OUT/sim.dll" -autotest -shotevery 0 "$@"

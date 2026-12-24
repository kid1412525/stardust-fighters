#!/bin/bash
# Headless simulation of SmallCraft + Shots against stub services (not part of the Unity project).
# Compiles with Unity's bundled Roslyn against .NET 8 reference assemblies and a small UnityEngine shim,
# then runs on Unity's bundled .NET 8 runtime.  Usage: Tools/check/sim_craft/run.sh [all|shim|duel|strike|battle|perf]
set -u
cd "$(dirname "$0")/../../.."
SC="/Applications/Unity/Hub/Editor/6000.5.9f1/Unity.app/Contents/Resources/Scripting"
DOTNET="$SC/DotNetSdk/dotnet"
CSC="$SC/DotNetSdk/sdk/8.0.318/Roslyn/bincore/csc.dll"
REF="$(ls -d "$SC"/DotNetSdk/packs/Microsoft.NETCore.App.Ref/*/ref/net8.0 | head -1)"
RTVER="$(ls "$SC/DotNetSdk/shared/Microsoft.NETCore.App" | head -1)"
OUT="${TMPDIR:-/tmp}/stardust_sim_craft"
mkdir -p "$OUT"
RSP="$OUT/sim.rsp"
{
  echo "-nologo -target:exe -optimize+ -nostdlib -langversion:9.0 -nowarn:CS0649,CS0414,CS0169,CS0067,CS8321 -out:\"$OUT/sim.dll\""
  for d in "$REF"/*.dll; do echo "-r:\"$d\""; done
  for f in Tools/check/sim_craft/UnityShim.cs Tools/check/sim_craft/Sim.cs Assets/Scripts/Core/Contracts.cs Assets/Scripts/Core/Layouts.cs Assets/Scripts/Core/WeakPoints.cs \
           Assets/Scripts/Logic/SmallCraft.cs Assets/Scripts/Logic/Shots.cs; do
    echo "\"$f\""
  done
} > "$RSP"
DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 "$DOTNET" "$CSC" "@$RSP" || { echo "SIM BUILD FAILED"; exit 2; }
cat > "$OUT/sim.runtimeconfig.json" <<EOF
{ "runtimeOptions": { "tfm": "net8.0", "framework": { "name": "Microsoft.NETCore.App", "version": "$RTVER" } } }
EOF
DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 "$DOTNET" exec --runtimeconfig "$OUT/sim.runtimeconfig.json" "$OUT/sim.dll" "$@"

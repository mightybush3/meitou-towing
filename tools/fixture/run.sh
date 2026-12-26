#!/usr/bin/env bash
# Headless M0 measurements on a copy of a save. Reads the game folders only; the save, the framework and the runabout are
# copied into the work folder.
#
#   tools/fixture/run.sh <empty work folder> <save folder>
#
# VF_DIR: the installed Workshop framework. RUNABOUT: the built meitou-vehicles folder (out/MeitouVehicles of that repo).
set -eu

H=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)
command -v cygpath >/dev/null && H=$(cygpath -m "$H")
WORK=${1:?usage: run.sh <work folder> <save folder>}
SAVE=${2:?usage: run.sh <work folder> <save folder>}
VF_DIR=${VF_DIR:?set VF_DIR to the Steam Workshop folder for Vehicle Framework (3851326722)}
RUNABOUT=${RUNABOUT:-$H/../Meitou-Vehicles/out/MeitouVehicles}
# The course ends after 3045 ticks.
TICKS=3060
RELOAD_AT=600

dotnet build "$H/MeitouTowing.csproj" -c Release --nologo -v q
dotnet build "$H/tools/fixture/TowingFixture.csproj" -c Release --nologo -v q
dotnet build "$H/tools/runner/TowingRunner.csproj" -c Release --nologo -v q

mkdir -p "$WORK"
command -v cygpath >/dev/null && WORK=$(cygpath -m "$WORK")
# The work folder must be empty: nothing in it is removed. The engine takes a mod's name from its folder.
[ -z "$(ls -A "$WORK")" ] || { echo "work folder not empty: $WORK" >&2; exit 2; }
cp -r "$VF_DIR" "$WORK/VehicleFramework"
cp -r "$RUNABOUT" "$WORK/MeitouVehicles"
cp -r "$SAVE" "$WORK/save"
MODS=("$WORK/VehicleFramework" "$WORK/MeitouVehicles" "$H/out/MeitouTowing" "$H/tools/fixture/out")
runner="$H/tools/runner/out/TowingRunner.dll"

# $1: run name; $2: engine part ('' = stock); the rest of the environment sets the drawbar.
measure() {
    MVT_CSV="$WORK/$1.csv" MVT_ENGINE="$2" dotnet "$runner" run "$WORK/save" $TICKS "${MODS[@]}" >"$WORK/$1.log" 2>&1
    echo "== $1: $(grep -c 'FAIL' "$WORK/$1.log" || true) FAIL, $(grep -c 'DAMAGE' "$WORK/$1.log" || true) damage"
}

measure stock ""
measure tuned mv-engine-tuned
# The control: the tuned runabout on the same course with no trailer hitched.
MVT_NO_HITCH=1 measure alone mv-engine-tuned

MVT_CSV="$WORK/reload.csv" dotnet "$runner" reload "$WORK/save" $TICKS $RELOAD_AT "$WORK/captured" "${MODS[@]}" >"$WORK/reload.log" 2>&1
grep -E 'saved after|FAIL|^ran' "$WORK/reload.log"

# Determinism: 1 thread twice, then 4.
dotnet "$runner" check "$WORK/save" $TICKS "${MODS[@]}" >"$WORK/check.log" 2>&1 && echo "exit 0" >>"$WORK/check.log" || echo "exit $?" >>"$WORK/check.log"
grep -E '^(ok|PASS|DIFFERS|world|warning|exit)|FAIL' "$WORK/check.log"

python -I "$H/tools/fixture/analyze.py" "$WORK/stock.csv" "$WORK/tuned.csv" "$WORK/alone.csv" --reload "$WORK/reload.csv" "$RELOAD_AT"

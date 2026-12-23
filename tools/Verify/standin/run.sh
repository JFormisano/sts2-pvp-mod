#!/usr/bin/env bash
# Tests the CLI and src/Game/Verify against a small app made with the game's engine, without the game.
# Usage: GODOT=/path/to/Godot_v4.5.1-stable_mono_linux.x86_64 tools/Verify/standin/run.sh   (Linux; needs xvfb, a window manager and the .NET 8 SDK)
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
: "${GODOT:?Set GODOT to the Godot 4.5.1 mono program}"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
export TMPDIR=$work XDG_DATA_HOME=$work/data   # its own mark of the open run and list of runs
dotnet build -v q "$here/StandIn.csproj"
dotnet build -v q "$here/../Verify.csproj" -o "$work/cli"
verify() { "$work/cli/verify" "$@"; }

# A game folder with a mod in it, and a new build to try.
mkdir -p "$work/game/mods/Sts2Pvp" "$work/build"
echo old > "$work/game/mods/Sts2Pvp/Sts2Pvp.dll"; echo old > "$work/game/mods/Sts2Pvp/Sts2Pvp.json"
echo new > "$work/build/Sts2Pvp.dll"; echo new > "$work/build/Sts2Pvp.json"; echo 1234567 > "$work/build/commit.txt"
ln -s "$GODOT" "$work/game/StandIn"; ln -s "$(dirname "$GODOT")/GodotSharp" "$work/game/GodotSharp"

cd "$here"
out=${OUT:-$work/out}
verify start --out "$out" --mod "$work/build" --copies 2 --game "$work/game" --exe StandIn --exe-arg --audio-driver --exe-arg Dummy --exe-arg --path --exe-arg "$here"
grep -q new "$work/game/mods/Sts2Pvp/Sts2Pvp.dll"

failed=0
verify run "$here/check.steps" || failed=1
# These have to be refused, with a reason.
refuse() { local want=$1; shift; if text=$(verify "$@" 2>&1); then echo "FAIL: '$*' went through"; failed=1; elif [[ $text != *"$want"* ]]; then echo "FAIL: '$*' said: $text"; failed=1; else echo "ok   refused: $*"; fi; }
refuse "in front of it" click Buried
refuse "switched off" click Ready
refuse "2 matches" click Twin
refuse "Nothing on the screen" click Nowhere
verify stop || failed=1
grep -q old "$work/game/mods/Sts2Pvp/Sts2Pvp.dll" || { echo "FAIL: the mod was not put back"; failed=1; }
head -8 "$out/report.md"
grep -q "everything the game wrote" "$out/report.md" || { echo "FAIL: the game's own log is missing"; failed=1; }

# A copy crashes while filmed, and the session never comes back: the run closes itself, and the report says so.
start() { local to=$1; shift; verify start --out "$to" --mod "$work/build" --game "$work/game" --exe StandIn "$@"; }
want() { if grep -qE -- "$1" "$2"; then echo "ok   report: $1"; else echo "FAIL: not in the report: $1"; failed=1; fi; }
out2=$out-left
start "$out2" --copies 2 --idle 0.15 --guest-env STS2PVP_AUTOMATCH=lose --exe-arg --audio-driver --exe-arg Dummy --exe-arg --path --exe-arg "$here"
verify check text "nothing yet" || failed=1
verify film left
verify guest film crash
sleep 1
kill -9 "$(grep -A3 '"Name": "guest"' "$out2/run.json" | grep -oP '"Pid": \K\d+')"
for _ in $(seq 40); do [ -f "$out2/report.md" ] && break; sleep 1; done
want "^# FAIL" "$out2/report.md"
want "the guest was still running at the end" "$out2/report.md"
want "closed by itself" "$out2/report.md"
want "films/host-left.mp4" "$out2/report.md"
want "films/guest-crash.mp4" "$out2/report.md"
want "guest: started with STS2PVP_AUTOMATCH=lose" "$out2/report.md"
grep -q old "$work/game/mods/Sts2Pvp/Sts2Pvp.dll" || { echo "FAIL: the mod was not put back after a dead session"; failed=1; }

# Ctrl+C while the game is starting.
printf '#!/bin/sh\nexec sleep 60\n' > "$work/game/Never"; chmod +x "$work/game/Never"
set -m; "$work/cli/verify" start --out "$out-stopped" --mod "$work/build" --game "$work/game" --exe Never & starting=$!; set +m
sleep 3; kill -INT $starting; wait $starting || true
if grep -q old "$work/game/mods/Sts2Pvp/Sts2Pvp.dll" && ! verify status 2>/dev/null; then echo "ok   Ctrl+C puts the mod back"; else echo "FAIL: Ctrl+C left something"; failed=1; fi
exit $failed

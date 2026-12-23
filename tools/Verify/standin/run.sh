#!/usr/bin/env bash
# Tests the CLI and src/Game/Verify against a small app made with the game's engine, without the game.
# Usage: GODOT=/path/to/Godot_v4.5.1-stable_mono_linux.x86_64 tools/Verify/standin/run.sh   (Linux; needs xvfb, a window manager and the .NET 8 SDK)
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
: "${GODOT:?Set GODOT to the Godot 4.5.1 mono program}"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
export TMPDIR=$work   # its own mark of the open run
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
verify start --out "$out" --mod "$work/build" --copies 2 --game "$work/game" --exe StandIn --exe-arg --path --exe-arg "$here"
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
exit $failed

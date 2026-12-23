#!/usr/bin/env bash
# Runs the TLA+ models. See README.md in this folder.
#   proofs/run.sh                 every model, after the drift check
#   proofs/run.sh link            the models in proofs/link
#   proofs/run.sh drift [folder]  only: has the code changed since the models were checked against it? (instant, no Java)
#   proofs/run.sh accept <folder> the model has been compared with today's code: note that in its covers.txt
set -euo pipefail
cd "$(dirname "$0")/.."

VERSION=1.7.4
SHA256=936a262061c914694dfd669a543be24573c45d5aa0ff20a8b96b23d01e050e88
JAR="${TLA_JAR:-${XDG_CACHE_HOME:-$HOME/.cache}/sts2pvp/tla2tools-$VERSION.jar}"

folders() { # the named folder, or every folder with a model
    if [ $# -gt 0 ]; then
        echo "proofs/$1"
    else
        for f in proofs/*/; do if compgen -G "$f*.cfg" >/dev/null; then echo "${f%/}"; fi; done
    fi
}

drift() { # compares each covers.txt with the files as they are now
    local bad=0 folder hash path now
    for folder in $(folders "$@"); do
        [ -f "$folder/covers.txt" ] || { echo "MISSING  $folder/covers.txt"; bad=1; continue; }
        while read -r hash path || [ -n "$hash" ]; do
            case "$hash" in ''|'#'*) continue ;; esac
            now=$(git hash-object "$path" 2>/dev/null || echo gone)
            [ "$now" = "$hash" ] && continue
            echo "CHANGED  $path (covered by $folder)"; bad=1
        done < "$folder/covers.txt"
    done
    [ $bad = 0 ] && echo "drift: none"
    return $bad
}

accept() {
    local file="proofs/$1/covers.txt" out hash path
    [ -f "$file" ] || { echo "no $file" >&2; exit 2; }
    out=$(while read -r hash path || [ -n "$hash" ]; do
        case "$hash" in
            ''|'#'*) echo "$hash${path:+ $path}" ;;
            *) hash=$(git hash-object "$path") || { echo "$file lists a file that is not there; fix that line" >&2; exit 2; }
               echo "$hash $path" ;;
        esac
    done < "$file")
    printf '%s\n' "$out" > "$file"
    echo "updated $file"
}

get_jar() {
    [ -f "$JAR" ] && return
    mkdir -p "$(dirname "$JAR")"
    echo "downloading the TLA+ checker $VERSION"
    curl -fsSL -o "$JAR.part" "https://github.com/tlaplus/tlaplus/releases/download/v$VERSION/tla2tools.jar" || { echo "could not download tla2tools.jar" >&2; exit 2; }
    echo "$SHA256  $JAR.part" | sha256sum -c - >/dev/null || { rm -f "$JAR.part"; echo "tla2tools.jar has the wrong checksum" >&2; exit 2; }
    mv "$JAR.part" "$JAR"
}

run() {
    local bad=0 folder cfg name module want code log states
    get_jar
    work=$(mktemp -d) # not local: the trap runs after this function
    trap 'rm -rf "$work"' EXIT
    for folder in $(folders "$@"); do
        for cfg in "$folder"/*.cfg; do
            name=$(basename "$cfg" .cfg); module=${name%%.*}; log="$work/$name.log"
            case "$name" in *.fails) want=fail ;; *) want=pass ;; esac
            code=0
            mkdir "$work/$name.tmp" # TLC unpacks its own modules there; two runs sharing one can fail to parse
            java -XX:+UseParallelGC -Djava.io.tmpdir="$work/$name.tmp" -DTLA-Library="$PWD/proofs/common" -cp "$JAR" tlc2.TLC \
                -workers auto -metadir "$work/$name" -config "$PWD/$cfg" "$PWD/$folder/$module.tla" >"$log" 2>&1 || code=$?
            # TLC exits with 0 when all is well, 10 to 14 when it found a counterexample, and anything else when the model itself is broken.
            states=$(grep -oE '[0-9,]+ distinct states found' "$log" | tail -1 || true)
            if [ $code = 0 ] && [ $want = pass ]; then echo "ok       $folder/$name  ($states)"
            elif [ $code -ge 10 ] && [ $code -le 14 ] && [ $want = fail ]; then echo "ok       $folder/$name  (failed, as it must)"
            else
                bad=1; echo "NOT OK   $folder/$name  (wanted: $want, TLC exit code $code)"
                sed -n '/^Error:/,$p' "$log" | head -200
            fi
        done
    done
    return $bad
}

known() { # stops at a mistyped folder name
    [ $# = 0 ] || [ -d "proofs/$1" ] || { echo "no such folder: proofs/$1" >&2; exit 2; }
}

case "${1:-}" in
    drift) shift; known "$@"; drift "$@" ;;
    accept) [ $# = 2 ] || { echo "usage: proofs/run.sh accept <folder>" >&2; exit 2; }; accept "$2" ;;
    *) known "$@"; status=0; drift "$@" || status=1; run "$@" || status=1; exit $status ;;
esac

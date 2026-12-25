#!/bin/bash
# What a view costs the GPU, in watts (docs/profiling.md "The GPU"): tools/gpuwatts.sh LABEL FRAMES [the game's flags...]
# The flags should race the world to a moment and all but stop it there (-frametimes=@HH:MM,0.01), so every frame is the same
# picture; FRAMES ends the run some 12 s after it. NVIDIA only. EXE= another build, SIZE= the window, OUT= where the logs and stills go.
EXE=${EXE:-$(dirname "$0")/../src/Fleetwright/bin/DevRelease/net10.0/Fleetwright.exe}
out=${OUT:-${TMPDIR:-/tmp}/gpuwatts}; mkdir -p "$out"
label=$1; frames=$2; shift 2
( while :; do nvidia-smi --query-gpu=power.draw,clocks.gr --format=csv,noheader,nounits; sleep 0.25; done > "$out/$label.pw" ) & sampler=$!
timeout "${CAP:-90}" "$EXE" "$@" -gputime -size="${SIZE:-3840x2160}" -screenshot="$frames" -output="$(cygpath -m "$out")/$label.png" > "$out/$label.log" 2>&1
kill $sampler
ms=$(grep -o "gputime): mean [0-9.]*" "$out/$label.log" | grep -o "[0-9.]*$")
[ -z "$ms" ] && { echo "$label: no frame times: the window was covered, or the run was cut off at ${CAP:-90} s"; exit 1; }
# the steady stretch: not the last seconds, when the run is closing
tail -32 "$out/$label.pw" | head -22 | awk -F, -v m="$ms" -v l="$label" '{p+=$1; q+=$1*$1; c+=$2; n++}
    END {printf "%-24s %4.0f W (sd %.0f)  %4.0f MHz  %s ms\n", l, p/n, sqrt(q/n - p*p/n/n), c/n, m}'

#!/usr/bin/env bash
# Run only in a dedicated Linux X server with synthetic clipboard data.
set -eu
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
temp="$(mktemp -d)"
trap 'rm -rf -- "$temp"' EXIT
sed -e 's/ || Environment.OSVersion.Platform != PlatformID.Win32NT//g' -e 's/"[a-z0-9]*\.dll"/"libclipshim.so"/g' "$here/../../src/ClipStore.cs" > "$temp/ClipSim.cs"
gcc -Wall -fPIC -shared -o "$temp/libclipshim.so" "$here/shim.c"
mcs -langversion:5 -r:System.Drawing -r:System.Windows.Forms "$temp/ClipSim.cs" "$here/shim.cs" -out:"$temp/shim.exe"
mono "$temp/shim.exe"

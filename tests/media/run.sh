#!/usr/bin/env bash
# Linux only. Exercise media commands in a disposable Mono build linked to
# synthetic WinRT and Core Audio vtables. No actual player, device or key events.
set -e
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
sourcefile="${1:-$here/../../src/Media.cs}"
temp="$(mktemp -d)"
trap 'rm -rf -- "$temp"' EXIT
gcc -std=c11 -shared -fPIC -o "$temp/libfake.so" "$here/MockAudio.c"
sed -e 's/Environment.OSVersion.Platform != PlatformID.Win32NT/Environment.OSVersion.Platform == PlatformID.Win32NT/' \
    -e 's/\(combase\|user32\|shcore\|ole32\)\.dll/fake/g' "$sourcefile" > "$temp/Media.cs"
mcs -langversion:5 "$here/MediaTests.cs" "$temp/Media.cs" -out:"$temp/MediaTests.exe"
export LD_LIBRARY_PATH="$temp:${LD_LIBRARY_PATH:-}"
mono "$temp/MediaTests.exe"

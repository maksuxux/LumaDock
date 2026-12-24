#!/usr/bin/env bash
# Linux, GCC and Mono. Only the disposable test build calls the synthetic COM library.
set -e
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
sourcefile="${1:-$here/../../src/Mic.cs}"
temp="$(mktemp -d)"
trap 'rm -rf -- "$temp"' EXIT
gcc -std=c11 -Wall -Wextra -Werror -fPIC -shared -o "$temp/libmockmic.so" "$here/MockMic.c"
sed -e 's/Environment.OSVersion.Platform == PlatformID.Win32NT/Environment.OSVersion.Platform != PlatformID.Win32NT/' \
    -e 's/ole32\.dll/mockmic/g' "$sourcefile" > "$temp/Mic.cs"
mcs -langversion:6 -warnaserror "$here/MicTests.cs" "$temp/Mic.cs" -out:"$temp/MicTests.exe"
export LD_LIBRARY_PATH="$temp:${LD_LIBRARY_PATH:-}"
mono "$temp/MicTests.exe"

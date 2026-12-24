#!/usr/bin/env bash
# Linux, GCC and Mono. Only the disposable build uses the synthetic COM library.
set -e
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
sourcefile="${1:-$here/../../src/Mixer.cs}"
temp="$(mktemp -d)"
trap 'rm -rf -- "$temp"' EXIT
gcc -std=c11 -Wall -Wextra -Werror -fPIC -shared -o "$temp/libmockmixer.so" "$here/MockMixer.c"
sed -e 's/Environment.OSVersion.Platform != PlatformID.Win32NT/Environment.OSVersion.Platform == PlatformID.Win32NT/' \
    -e 's/ole32\.dll/mockmixer/g' "$sourcefile" > "$temp/Mixer.cs"
mcs -langversion:6 -warnaserror "$here/MixerTests.cs" "$temp/Mixer.cs" -out:"$temp/MixerTests.exe"
export LD_LIBRARY_PATH="$temp:${LD_LIBRARY_PATH:-}"
mono "$temp/MixerTests.exe"

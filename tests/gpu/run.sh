#!/usr/bin/env bash
# Linux only. Stand-in for the Windows loader and NVIDIA driver. Optionally
# set NVML_INCLUDE to the directory containing NVIDIA's nvml.h (API 13).
set -eu
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
temp="$(mktemp -d)"
trap 'rm -rf -- "$temp"' EXIT
extra=()
if [ -n "${NVML_INCLUDE:-}" ]; then
    extra=(-DUSE_NVML_HEADER -I"$NVML_INCLUDE" -Wno-deprecated-declarations)
fi
gcc -Wall -Werror -std=c11 -shared -fPIC "${extra[@]}" -o "$temp/libsim_gpu.so" "$here/MockGpu.c"
sed -e 's/Environment.OSVersion.Platform != PlatformID.Win32NT/Environment.OSVersion.Platform == PlatformID.Win32NT/' \
    -e 's/Environment.SystemDirectory/@"C:\\Windows\\System32"/' \
    -e 's/Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)/@"C:\\Program Files"/' \
    -e 's/kernel32.dll/libsim_gpu.so/g' -e 's/IdleMilliseconds = 8000/IdleMilliseconds = 300/' \
    "$here/../../src/Gpu.cs" > "$temp/Gpu.cs"
mcs -langversion:5 -warnaserror "$temp/Gpu.cs" "$here/GpuTests.cs" -out:"$temp/GpuTests.exe"
mono "$temp/GpuTests.exe"

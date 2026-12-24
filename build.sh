#!/usr/bin/env bash
# Linux cross build for .NET Framework 4.8. Set NET48_REFS to the v4.8
# folder of Microsoft.NETFramework.ReferenceAssemblies.net48.
set -eu
cd "$(dirname "$0")"
mkdir -p out
( cd src && x86_64-w64-mingw32-windres --preprocessor=cpp -O res -i LumaDock.rc -o ../out/LumaDock.res )
refs="${NET48_REFS:-/usr/lib/mono/4.8-api}"
if [ ! -f "$refs/mscorlib.dll" ]; then
  echo 'Set NET48_REFS to the .NET Framework 4.8 reference assemblies directory' >&2
  exit 1
fi
mcs -noconfig -nostdlib -langversion:6 -warnaserror -target:winexe -platform:x64 -optimize+ \
 -out:out/LumaDock.exe -win32res:out/LumaDock.res -r:"$refs/mscorlib.dll" -r:"$refs/System.dll" \
 -r:"$refs/System.Core.dll" -r:"$refs/System.Drawing.dll" -r:"$refs/System.Windows.Forms.dll" src/*.cs

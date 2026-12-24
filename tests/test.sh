#!/usr/bin/env bash
# Run in project root via bash tests/test.sh. No access to real Windows clipboard.
set -eu
dir="$(mktemp -d)"
trap 'rm -rf -- "$dir"' EXIT
mcs -langversion:6 -warnaserror -out:"$dir/Model.exe" src/Agenda.cs src/Model.cs tests/ModelTests.cs
mono "$dir/Model.exe"
mcs -langversion:6 -warnaserror -out:"$dir/Stats.exe" src/Stats.cs tests/StatsTests.cs
mono "$dir/Stats.exe"
mcs -langversion:6 -warnaserror -out:"$dir/Clips.exe" -r:System.Drawing -r:System.Windows.Forms src/ClipStore.cs tests/ClipTests.cs
mono "$dir/Clips.exe"
mcs -langversion:6 -warnaserror -out:"$dir/Search.exe" src/QuickSearch.cs tests/SearchTests.cs
mono "$dir/Search.exe"
mcs -langversion:6 -warnaserror -out:"$dir/Laps.exe" src/Laps.cs tests/LapTests.cs
mono "$dir/Laps.exe"
mcs -langversion:6 -warnaserror -out:"$dir/Agenda.exe" src/Agenda.cs tests/AgendaTests.cs
mono "$dir/Agenda.exe"
mcs -langversion:6 -warnaserror -out:"$dir/Focus.exe" src/Agenda.cs src/Model.cs src/Focus.cs tests/FocusTests.cs
mono "$dir/Focus.exe"
mcs -langversion:6 -warnaserror -out:"$dir/Palette.exe" -r:System.Drawing src/Palette.cs tests/PaletteTests.cs
mono "$dir/Palette.exe"
bash tests/mic/run.sh
bash tests/media/run.sh
bash tests/mixer/run.sh
bash tests/gpu/run.sh
if [ "${RUN_UI:-0}" = "1" ]; then
  mcs -langversion:6 -main:LumaDock.UiTests -out:"$dir/UI.exe" -r:System.Drawing -r:System.Windows.Forms src/*.cs tests/UiTests.cs
  mono "$dir/UI.exe"
  mcs -langversion:6 -main:LumaDock.MotionTests -out:"$dir/Motion.exe" -r:System.Drawing -r:System.Windows.Forms src/*.cs tests/MotionTests.cs
  mono "$dir/Motion.exe"
  mcs -langversion:6 -define:PALETTE_UI -main:PaletteTests -r:System.Windows.Forms -r:System.Drawing -out:"$dir/PaletteUI.exe" src/*.cs tests/PaletteTests.cs
  mono "$dir/PaletteUI.exe"
  bash tests/clipboard/run.sh
fi

#!/bin/bash
# Enter Play mode with the game's save redirected to a temp folder. Prints SAFE <folder>, or ABORT.
P="C:/Users/7800X3D/Projects/GameBack/escape-unity"
T=/c/Users/7800X3D/Projects/GameBack/.esc-tools
S="/c/Users/7800X3D/AppData/LocalLow/GameBack/Escape"
U="unity command --caller plugin --skill unity-cli --project-path $P"
# The user played since the last backup? Then the CURRENT save is the truth: refresh the backup from it.
if [ -f "$S/save.json" ] && ! cmp -s "$S/save.json" "$T/save_backup/save.json"; then
  cp -p "$S/save.json" "$T/save_backup/save.json"
  [ -f "$S/save.json.bak" ] && cp -p "$S/save.json.bak" "$T/save_backup/save.json.bak"
  cp -p "$S/save.json" "$T/save_backup/save_$(date +%Y%m%d_%H%M%S).json"
  echo "BACKUP_REFRESHED"
fi
# Same for the settings file (the Settings screen writes it directly, not through SaveData.Folder).
if [ -f "$S/settings.json" ] && ! cmp -s "$S/settings.json" "$T/save_backup/settings.json"; then
  cp -p "$S/settings.json" "$T/save_backup/settings.json"
  echo "SETTINGS_BACKUP_REFRESHED"
fi
$U editor.playmode start >/dev/null 2>&1
r=""
for i in $(seq 1 60); do
  # A start request right after a recompile can get swallowed: ask again every 12 s.
  if [ $((i % 12)) -eq 0 ]; then $U editor.playmode start >/dev/null 2>&1; fi
  r=$($U script eval 'return UnityEngine.Application.isPlaying && UnityEngine.Object.FindAnyObjectByType<Escape.GameManager>() != null ? "PLAYING" : "NOTYET";' 2>/dev/null | tail -1)
  echo "$r" | grep -q "PLAYING" && break
  sleep 1
done
if ! echo "$r" | grep -q "PLAYING"; then
  echo "ABORT: Play mode did not start ($r)"
  $U editor.playmode stop >/dev/null 2>&1
  exit 1
fi
r=$($U script eval 'Escape.SaveData.Folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "EscapeTestSave"); return "SAFE " + Escape.SaveData.Folder;' 2>/dev/null | tail -1)
if ! echo "$r" | grep -q "SAFE .*EscapeTestSave"; then
  echo "ABORT: could not redirect the save ($r)"
  $U editor.playmode stop >/dev/null 2>&1
  exit 1
fi
echo "$r"

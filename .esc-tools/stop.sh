#!/bin/bash
# Leave Play mode, then make sure the real save is byte-identical to the backup (restore it if not).
P="C:/Users/7800X3D/Projects/GameBack/escape-unity"
T=/c/Users/7800X3D/Projects/GameBack/.esc-tools
S="/c/Users/7800X3D/AppData/LocalLow/GameBack/Escape"
U="unity command --caller plugin --skill unity-cli --project-path $P"
$U editor.playmode stop >/dev/null 2>&1
for i in $(seq 1 30); do
  r=$($U script eval 'return UnityEngine.Application.isPlaying ? "PLAYING" : "STOPPED";' 2>/dev/null | tail -1)
  echo "$r" | grep -q "STOPPED" && break
  sleep 1
done
if cmp -s "$S/save.json" "$T/save_backup/save.json"; then
  echo "SAVE_OK"
else
  cp -p "$T/save_backup/save.json" "$S/save.json"
  [ -f "$T/save_backup/save.json.bak" ] && cp -p "$T/save_backup/save.json.bak" "$S/save.json.bak"
  echo "SAVE_RESTORED (the test had changed it)"
fi
if [ -f "$T/save_backup/settings.json" ] && ! cmp -s "$S/settings.json" "$T/save_backup/settings.json"; then
  cp -p "$T/save_backup/settings.json" "$S/settings.json"
  echo "SETTINGS_RESTORED (the test had changed them)"
fi

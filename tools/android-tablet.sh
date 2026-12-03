#!/usr/bin/env bash
# Stage 5 (T0–T1): the facts of a tablet emulator, then the T1 verdicts. Installs the test APK; starts it cold in landscape
# (the first frame and the orientation asked); opens it in portrait and turns it to landscape (it turns, in the same
# process, the activity not made again); runs the tablet probe (the smallest width, the window, the display, the
# launcher's DesiredMinimum, the orientation asked and the manifest's; a probe picture set once with "Fill"); then the
# home screen in both positions (does the system keep the middle?). Every fact is kept before any verdict.
# Usage: tools/android-tablet.sh <apk> <out dir>
set -euo pipefail
apk=$1; out=$2; pkg=yydev.laterna.test
mkdir -p "$out"
adb wait-for-device
adb install -r "$apk"
adb shell settings put system accelerometer_rotation 0
# CI 03.12: "settings put user_rotation" did not turn the tablet emulator (the display stayed ROTATION_0) — the window
# manager's own lock does; the settings key is only the fallback. A tablet's natural position may be landscape
# (pixel_tablet: 2560x1600 at rotation 0), so "landscape" and "portrait" are taken from the display's size, not the number.
rotate() { adb shell cmd window user-rotation lock "$1" >/dev/null 2>&1 || adb shell settings put system user_rotation "$1"; sleep 4; }
# Review: dumpsys to a file first, then grep (a grep that stops early under pipefail cut the pipe and gave two lines).
displays() { adb shell dumpsys window displays > "$out/.displays" 2>/dev/null || true; tr -d '\r' < "$out/.displays" > "$out/.displays.txt"; }
field() { displays; local v; v=$(grep -m1 -oE "$1=ROTATION_[0-9]+" "$out/.displays.txt" || true); echo "${v:-?}"; }
facts() { displays; grep -E "mCurrentRotation|mUserRotation|init=|cur=|app=" "$out/.displays.txt" > "$out/$1-window.txt" || true; }
size() { python3 -I -c "import struct,sys; d=open(sys.argv[1],'rb').read(24); w,h=struct.unpack('>II',d[16:24]); print(w,h)" "$1" 2>/dev/null || echo "0 0"; }
wide() { read -r w h <<<"$(size "$1")"; [ "$w" -gt "$h" ]; }
# Review: a missing or broken screenshot gives 0x0 — no proof either way.
shot() { read -r w h <<<"$(size "$1")"; [ "$w" -gt 0 ] && [ "$h" -gt 0 ] || { echo "no screenshot: $(basename "$1")"; exit 1; }; }
# The whole log (a dump cut by adb ends in the middle of a line: read again then), kept before every "logcat -c".
keep_log() { for _ in 1 2 3; do adb logcat -d > "$out/logcat-$1.txt" && [ "$(tail -c 1 "$out/logcat-$1.txt" | od -An -c | tr -d ' ')" = '\n' ] && break; sleep 2; done; }
: > "$out/.pids"
note_pid() { local p; p=$(adb shell pidof "$pkg" | tr -d '\r' || true); echo "${p:-}" >> "$out/.pids"; echo "${p:-none}"; }
rotate 0
displays
read -r cw ch <<<"$(grep -m1 -oE "cur=[0-9]+x[0-9]+" "$out/.displays.txt" | tr 'x=' '  ' | awk '{print $2, $3}' || true)"
if [ "${cw:-0}" -gt "${ch:-0}" ]; then land=0; port=1; else land=1; port=0; fi
echo "natural display ${cw:-?}x${ch:-?}: landscape = rotation $land"
# T1: a cold start in landscape — no fixed orientation asked (CI 03.12: a manifest resource was resolved without the
# screen's width and a tablet asked for portrait; the manifest now asks none), and the first frame is landscape.
rotate "$land"
adb logcat -c; adb logcat -b events -c || true
adb shell am start -W -n "$pkg/yydev.laterna.MainActivity" > "$out/cold-start.txt" || true; sleep 1
adb exec-out screencap -p > "$out/cold-first.png" || true
sleep 8
adb exec-out screencap -p > "$out/cold-later.png" || true
adb logcat -b events -d | grep -E "wm_set_requested_orientation|wm_create_activity|wm_restart_activity|configuration_changed" > "$out/cold-events.txt" || true
tail -5 "$out/cold-events.txt"
note_pid >/dev/null; keep_log cold
adb shell am force-stop "$pkg"; sleep 2
# T1: opened in portrait, turned to landscape.
rotate "$port"
adb logcat -c
# CI 04.12: "monkey" unlocked the rotation (USER_ROTATION_FREE — its one event may be a turn, which thaws the lock), and
# the display followed the emulator's sensor; the app is started as the launcher does, and the lock is set again after it.
adb shell am start -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n "$pkg/yydev.laterna.MainActivity" >/dev/null || true
rotate "$port"; sleep 8
for _ in $(seq 1 15); do adb logcat -d | grep -q "Laterna *: Login self-check" && break; sleep 2; done
adb exec-out screencap -p > "$out/app-portrait.png" || true; facts app-portrait; u0=$(field mUserRotation)
pid0=$(note_pid); keep_log start
adb logcat -c
rotate "$land"
adb exec-out screencap -p > "$out/app-landscape.png" || true; facts app-landscape; u1=$(field mUserRotation)
pid1=$(note_pid)
adb shell dumpsys activity activities | tr -d '\r' | grep -E "requestedOrientation|ResumedActivity" | head -6 > "$out/app-landscape-activity.txt" || true
keep_log turn
adb logcat -c
adb shell am start -n "$pkg/yydev.laterna.MainActivity" --es laterna.selftest tablet >/dev/null
for _ in $(seq 1 30); do adb logcat -d | grep -q "Laterna *: Tablet probe" && break; sleep 2; done
note_pid >/dev/null; keep_log probe
probe=$(grep -E "Laterna *: Tablet probe" "$out/logcat-probe.txt" | tail -1 || true); echo "${probe:-no probe line}"
adb shell input keyevent KEYCODE_HOME; sleep 3
rotate "$port"
adb exec-out screencap -p > "$out/home-portrait.png" || true; facts home-portrait
rotate "$land"
adb exec-out screencap -p > "$out/home-landscape.png" || true; facts home-landscape
# T2: the probe's grid set three ways — "app" (as the app does now: the probe above), "whole" (the picture, no crop hint),
# "cover" (the plan: cut to at most the landscape proportions, scaled to cover a square of the longer side) — and the home
# screen read in both positions: which part of the picture, at what scale (facts in grid.txt, no verdict).
python3 -I tools/probe-grid.py "$out/home-portrait.png" "app portrait" >> "$out/grid.txt" 2>&1 || true
python3 -I tools/probe-grid.py "$out/home-landscape.png" "app landscape" >> "$out/grid.txt" 2>&1 || true
for way in whole cover; do
  adb logcat -c
  adb shell am start -n "$pkg/yydev.laterna.MainActivity" --es laterna.selftest tablet --es laterna.probe "$way" >/dev/null
  for _ in $(seq 1 30); do adb logcat -d | grep -q "Laterna *: Tablet probe" && break; sleep 2; done
  adb logcat -d | grep -E "Laterna *: Tablet probe" | tail -1 >> "$out/grid.txt" || true
  adb shell input keyevent KEYCODE_HOME; sleep 3
  rotate "$port"; adb exec-out screencap -p > "$out/home-$way-portrait.png" || true
  rotate "$land"; adb exec-out screencap -p > "$out/home-$way-landscape.png" || true
  python3 -I tools/probe-grid.py "$out/home-$way-portrait.png" "$way portrait" >> "$out/grid.txt" 2>&1 || true
  python3 -I tools/probe-grid.py "$out/home-$way-landscape.png" "$way landscape" >> "$out/grid.txt" 2>&1 || true
done
cat "$out/grid.txt"
rotate 0
adb shell dumpsys wallpaper | tr -d '\r' > "$out/wallpaper.txt" || true
note_pid >/dev/null; keep_log end
# Verdicts. A crash in any step (review: the log is cleared between steps — each step's log is kept and read; no
# "grep -q" after a pipe: under pipefail its early exit could cut the pipe and hide a crash).
pidre=$(tr ' ' '\n' < "$out/.pids" | grep -E '^[0-9]+$' | sort -u | paste -sd'|' - || true)
if cat "$out"/logcat-*.txt | grep -E "AndroidRuntime: Process: $pkg|FATAL EXCEPTION|Unhandled Exception" | grep -E "$pkg|^[0-9-]+ [0-9:.]+ +(${pidre:-none}) " >/dev/null; then
  echo "crash"; cat "$out"/logcat-*.txt | grep -E "AndroidRuntime: Process: $pkg|FATAL EXCEPTION|Unhandled Exception" | head -5; exit 1
fi
[ -n "$probe" ] && echo "$probe" | grep -q "Tablet probe ok" || { echo "no 'Tablet probe ok'"; exit 1; }
# The system took the lock (else the emulator is at fault, not the app); the user rotation does not hang on the app's request.
echo "user rotation: $u0 → $u1"
[ "$u0" != "?" ] && [ "$u1" != "?" ] || { echo "no mUserRotation in this Android's dumpsys: the turn is not known"; exit 1; }
[ "$u0" != "$u1" ] || { echo "the emulator did not turn ($u0)"; exit 1; }
echo "app: portrait $(size "$out/app-portrait.png" | tr ' ' x), landscape $(size "$out/app-landscape.png" | tr ' ' x); cold: first $(size "$out/cold-first.png" | tr ' ' x), later $(size "$out/cold-later.png" | tr ' ' x)"
for f in app-portrait app-landscape cold-first cold-later; do shot "$out/$f.png"; done
! wide "$out/app-portrait.png" && wide "$out/app-landscape.png" || { echo "the tablet app did not turn"; exit 1; }
[ "$pid0" = "$pid1" ] && [ "$pid0" != none ] || { echo "the turn did not keep the process ($pid0 → $pid1)"; exit 1; }
if grep -q "Laterna *: .*Activity created again" "$out/logcat-turn.txt"; then echo "a turn made the activity again"; exit 1; fi
wide "$out/cold-first.png" && wide "$out/cold-later.png" || { echo "a tablet started in landscape showed portrait"; exit 1; }
if grep -E "wm_set_requested_orientation: \[[0-9]+,$pkg/" "$out/cold-events.txt"; then echo "a tablet asked for a fixed orientation at the start"; exit 1; fi
# A screenshot is the display, not the window: a system that ignores the app's request (Android 16, large screens) would
# turn the display anyway — the app's own request is read from the probe.
echo "$probe" | grep -q "requested Unspecified" || { echo "the tablet asks for an orientation"; exit 1; }
echo "$probe" | grep -q "manifest Unspecified" || { echo "the manifest asks for an orientation"; exit 1; }
rm -f "$out/.displays" "$out/.displays.txt" "$out/.pids"
echo "tablet ok: pid $pid1"

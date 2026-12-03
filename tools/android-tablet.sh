#!/usr/bin/env bash
# Stage 5 (T0): the facts of a tablet emulator, for the plan's decisions — no verdicts by eye. Installs the test APK,
# opens it, takes the app in portrait and in landscape (does it turn, as Android 16 may do for targetSdk 36 on a large
# screen?), runs the tablet probe (the smallest width, the window, the display, the launcher's DesiredMinimum; a probe
# picture set once with "Fill"), then the home screen in portrait and in landscape (does the system keep the middle?).
# The app must not crash; everything else is facts in the artifacts.
# Usage: tools/android-tablet.sh <apk> <out dir>
set -euo pipefail
apk=$1; out=$2; pkg=yydev.laterna.test
mkdir -p "$out"
adb wait-for-device
adb install -r "$apk"
adb shell settings put system accelerometer_rotation 0
# T1 (CI, 03.12): "settings put user_rotation" did not turn the tablet emulator (the display stayed ROTATION_0) — the window
# manager's own lock does; the settings key is only the fallback. The natural position of a tablet may be landscape, so the
# checks compare the two positions (the sides swap), not "rotation 0 = portrait".
rotate() { adb shell cmd window user-rotation lock "$1" >/dev/null 2>&1 || adb shell settings put system user_rotation "$1"; sleep 4; }
rotation() { adb shell dumpsys window displays | tr -d '\r' | grep -m1 -oE "mCurrentRotation=ROTATION_[0-9]+" || echo "?"; }
facts() { adb shell dumpsys window displays | tr -d '\r' | grep -E "mCurrentRotation|init=|cur=|app=" | head -4 > "$out/$1-window.txt" || true; }
rotate 0
# T1 (review): a cold start in the other position — the orientation the system asks for at the start (CI 03.12: a manifest
# resource was resolved without the screen's width and a tablet asked for portrait; the manifest now asks none), the first frame.
rotate 1
adb logcat -b events -c || true
adb shell am start -W -n "$pkg/yydev.laterna.MainActivity" > "$out/cold-r1-start.txt" || true; sleep 1
adb exec-out screencap -p > "$out/cold-r1.png" || true
sleep 8
adb logcat -b events -d | grep -E "wm_set_requested_orientation|wm_create_activity|wm_restart_activity|configuration_changed" > "$out/cold-r1-events.txt" || true
tail -5 "$out/cold-r1-events.txt"
adb shell am force-stop "$pkg"; sleep 2
rotate 0
adb logcat -c
adb shell monkey -p "$pkg" -c android.intent.category.LAUNCHER 1 >/dev/null; sleep 12
for _ in $(seq 1 15); do adb logcat -d | grep -q "Laterna *: Login self-check" && break; sleep 2; done
adb exec-out screencap -p > "$out/app-r0.png" || true; facts app-r0; r0=$(rotation)
adb logcat -c
rotate 1
adb exec-out screencap -p > "$out/app-r1.png" || true; facts app-r1; r1=$(rotation)
adb shell dumpsys activity activities | tr -d '\r' | grep -E "requestedOrientation|ResumedActivity" | head -6 > "$out/app-r1-activity.txt" || true
adb logcat -d > "$out/logcat-turn.txt" || true
rotate 0
adb logcat -c
adb shell am start -n "$pkg/yydev.laterna.MainActivity" --es laterna.selftest tablet >/dev/null
for _ in $(seq 1 30); do adb logcat -d | grep -q "Laterna *: Tablet probe" && break; sleep 2; done
adb logcat -d > "$out/logcat-probe.txt" || true
grep -E "Tablet probe" "$out/logcat-probe.txt" | tail -1 || true
adb shell input keyevent KEYCODE_HOME; sleep 3
adb exec-out screencap -p > "$out/home-r0.png" || true; facts home-r0
rotate 1
adb exec-out screencap -p > "$out/home-r1.png" || true; facts home-r1
rotate 0
adb shell dumpsys wallpaper | tr -d '\r' > "$out/wallpaper.txt" || true
pid=$(adb shell pidof "$pkg" | tr -d '\r' || true)
adb logcat -d > "$out/logcat.txt" || true
if grep -E "AndroidRuntime: Process: $pkg|FATAL EXCEPTION" "$out/logcat.txt" | grep -q "$pkg"; then echo "crash"; exit 1; fi
grep -q "Laterna *: Tablet probe ok" "$out/logcat-probe.txt" || { echo "no 'Tablet probe ok'"; exit 1; }
# T1: the system turned (else the emulator, not the app, is at fault); the app turned with it (the sides swap); a turn does
# not make the activity again; a cold start in the other position asks for no fixed orientation (the manifest asks none).
echo "display: $r0 → $r1"
[ "$r0" != "$r1" ] || { echo "the emulator did not turn ($r0)"; exit 1; }
python3 -I -c "import struct,sys
def size(p):
    d=open(p,'rb').read(24); return struct.unpack('>II',d[16:24])
(aw,ah),(bw,bh)=size(sys.argv[1]),size(sys.argv[2]); print(f'app {aw}x{ah} → {bw}x{bh}')
sys.exit(0 if (aw>ah)!=(bw>bh) else 1)" "$out/app-r0.png" "$out/app-r1.png" || { echo "the tablet app did not turn"; exit 1; }
if grep -q "Laterna *: .*Activity created again" "$out/logcat-turn.txt"; then echo "a turn made the activity again"; exit 1; fi
if grep -E "wm_set_requested_orientation: \[[0-9]" "$out/cold-r1-events.txt"; then echo "a tablet asked for a fixed orientation at the start"; exit 1; fi
grep -E "Tablet probe" "$out/logcat-probe.txt" | tail -1 | grep -q "manifest Unspecified" || { echo "the manifest asks for an orientation"; exit 1; }
echo "tablet facts kept: pid ${pid:-none}"

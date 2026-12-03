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
adb shell settings put system user_rotation 0; sleep 2
rotate() { adb shell settings put system user_rotation "$1"; sleep 4; }
facts() { adb shell dumpsys window displays | tr -d '\r' | grep -E "mCurrentRotation|init=|cur=|app=" | head -4 > "$out/$1-window.txt" || true; }
# T1 (review): a cold start in landscape — what orientation the system asks for at the start (an @integer resource in the
# manifest may be resolved without the screen's width), and the first frame.
adb shell settings put system user_rotation 1; sleep 3
adb logcat -b events -c || true
adb shell am start -W -n "$pkg/yydev.laterna.MainActivity" > "$out/cold-landscape-start.txt" || true; sleep 1
adb exec-out screencap -p > "$out/cold-landscape.png" || true
sleep 8
adb logcat -b events -d | grep -E "wm_set_requested_orientation|wm_create_activity|wm_restart_activity|configuration_changed" > "$out/cold-landscape-events.txt" || true
cat "$out/cold-landscape-events.txt" | tail -5
adb shell am force-stop "$pkg"; sleep 2
adb shell settings put system user_rotation 0; sleep 3
adb logcat -c
adb shell monkey -p "$pkg" -c android.intent.category.LAUNCHER 1 >/dev/null; sleep 12
for _ in $(seq 1 15); do adb logcat -d | grep -q "Laterna *: Login self-check" && break; sleep 2; done
adb exec-out screencap -p > "$out/app-portrait.png" || true; facts app-portrait
adb logcat -c
rotate 1
adb exec-out screencap -p > "$out/app-landscape.png" || true; facts app-landscape
adb shell dumpsys activity activities | tr -d '\r' | grep -E "mLastReportedConfiguration|requestedOrientation|ResumedActivity" | head -6 > "$out/app-landscape-activity.txt" || true
adb logcat -d > "$out/logcat-turn.txt" || true
rotate 0
# T1: a tablet turns (the window's longer side follows the position); the turn does not make the activity again.
python3 -I -c "import struct,sys
def size(p):
    d=open(p,'rb').read(24); return struct.unpack('>II',d[16:24])
pw,ph=size(sys.argv[1]); lw,lh=size(sys.argv[2]); print(f'app portrait {pw}x{ph}, landscape {lw}x{lh}')
sys.exit(0 if ph>pw and lw>lh else 1)" "$out/app-portrait.png" "$out/app-landscape.png" || { echo "the tablet app did not turn"; exit 1; }
if grep -q "Laterna *: .*Activity created again" "$out/logcat-turn.txt"; then echo "a turn made the activity again"; exit 1; fi
adb logcat -c
adb shell am start -n "$pkg/yydev.laterna.MainActivity" --es laterna.selftest tablet >/dev/null
for _ in $(seq 1 30); do adb logcat -d | grep -q "Laterna *: Tablet probe" && break; sleep 2; done
adb logcat -d > "$out/logcat-probe.txt" || true
grep -E "Tablet probe" "$out/logcat-probe.txt" | tail -1 || true
adb shell input keyevent KEYCODE_HOME; sleep 3
adb exec-out screencap -p > "$out/home-portrait.png" || true; facts home-portrait
rotate 1
adb exec-out screencap -p > "$out/home-landscape.png" || true; facts home-landscape
rotate 0
adb shell dumpsys wallpaper | tr -d '\r' > "$out/wallpaper.txt" || true
pid=$(adb shell pidof "$pkg" | tr -d '\r' || true)
adb logcat -d > "$out/logcat.txt" || true
if grep -E "AndroidRuntime: Process: $pkg|FATAL EXCEPTION" "$out/logcat.txt" | grep -q "$pkg"; then echo "crash"; exit 1; fi
grep -q "Laterna *: Tablet probe ok" "$out/logcat-probe.txt" || { echo "no 'Tablet probe ok'"; exit 1; }
echo "tablet facts kept: pid ${pid:-none}"

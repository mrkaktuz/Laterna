#!/usr/bin/env bash
# Emulator smoke test of the test APK (stage 3, I0.3, I1.6): installs, starts, after 10 s the process lives, logcat has
# no FATAL / unhandled exception of the app, and a screenshot of the first page is kept (CI artifact); the system theme
# switched while the page is open does not crash it (I1.6); the system "Back" on the root page closes the page (the
# activity is gone from the foreground) without a crash. I3: the background jobs are planned (self-check), run when
# forced (rotation from the cache, sync without a session: nothing to do), and a 6000×3990 image goes onto every screen
# through the real setter (test intent) without a crash.
# Usage: tools/android-smoke.sh <apk> <out dir>
set -euo pipefail
apk=$1; out=$2; pkg=yydev.laterna.test
mkdir -p "$out"
adb wait-for-device
adb install -r "$apk"
adb logcat -c
adb shell monkey -p "$pkg" -c android.intent.category.LAUNCHER 1 >/dev/null
sleep 10
# A slow emulator: the sign-in page has done its self-check (so it is drawn) before the screenshot (≤ 30 s more).
for _ in $(seq 1 15); do adb logcat -d | grep -q "Laterna *: Login self-check" && break; sleep 2; done
# A busy emulator may show a system dialog ("Pixel Launcher isn't responding") over the app: close it, Laterna must have
# the focus before the screenshot and before Back (else the check would look at, or press, the dialog).
focused() { adb shell dumpsys window | tr -d '\r' | grep -E "mCurrentFocus=.*$pkg" >/dev/null; }
take_focus() {
  for _ in 1 2 3 4 5; do
    focused && return 0
    adb shell am broadcast -a android.intent.action.CLOSE_SYSTEM_DIALOGS >/dev/null 2>&1 || true
    sleep 3
  done
  focused || { echo "Laterna does not have the focus"; adb shell dumpsys window | grep -E "mCurrentFocus|mFocusedApp"; return 1; }
}
take_focus
adb logcat -d > "$out/logcat.txt" || true
adb exec-out screencap -p > "$out/first-page.png" || true
pid=$(adb shell pidof "$pkg" | tr -d '\r' || true)
[ -n "$pid" ] || { echo "the app is not running after 10 s"; grep -E "AndroidRuntime|$pkg" "$out/logcat.txt" | tail -40; exit 1; }
# Only our process: system apps of the google_apis image may log their own crashes.
if grep -E "AndroidRuntime: Process: $pkg|\( *$pid\):.*(FATAL EXCEPTION|Unhandled Exception)| $pid +[0-9]+ [EF] .*(FATAL EXCEPTION|Unhandled Exception)" "$out/logcat.txt"; then
  echo "crash in logcat"; exit 1
fi
# The Keystore protector works on this system (test APKs check it at start, I1.5).
grep -q "Laterna *: Keystore self-check ok" "$out/logcat.txt" || { echo "no 'Keystore self-check ok' in logcat"; grep -E "Keystore self-check" "$out/logcat.txt"; exit 1; }
# The background jobs are planned as intended (I3).
grep -q "Laterna *: Jobs self-check ok" "$out/logcat.txt" || { echo "no 'Jobs self-check ok' in logcat"; grep -E "Jobs self-check" "$out/logcat.txt"; exit 1; }
# The sign-in page (I2.6): "Next" inactive with an empty field, a pasted number cleaned, nothing sent.
grep -q "Laterna *: Login self-check ok" "$out/logcat.txt" || { echo "no 'Login self-check ok' in logcat"; grep -E "Login self-check" "$out/logcat.txt"; exit 1; }
# Nothing of a number reaches logcat (the self-check's number included; privacy review В3).
if grep -E "671234567|67 123 45 67" "$out/logcat.txt"; then echo "a phone number in logcat"; exit 1; fi
# The first page was drawn: text on the page (system bars aside), not an empty or one-colour frame.
python3 -I "$(dirname "$0")/check_apk.py" screen "$out/first-page.png"

# The log into a file, whole: adb sometimes ends the dump early (a file of 4096 bytes cut in the middle of a line, API 35) —
# read again until it exits well and has the line waited for (at most 5 times; a "failed" line stays a failed one).
dump_log() { # file, the line waited for
  for _ in 1 2 3 4 5; do
    if adb logcat -d > "$1" && grep -q "$2" "$1"; then return 0; fi
    echo "note: the log was not read whole ($(wc -c < "$1") bytes), again"; sleep 2
  done
  return 0 # the check after it says what is missing
}
crashed() {
  # Review: the whole log, like dump_log (a cut dump could lose the FATAL line and a crash pass for a success).
  # A dump cut with exit code 0 (API 35) ends in the middle of a line: read again then too.
  for _ in 1 2 3; do adb logcat -d > "$out/logcat-$1.txt" && [ "$(tail -c 1 "$out/logcat-$1.txt" | od -An -c | tr -d ' ')" = '\n' ] && break; sleep 2; done
  grep -E "AndroidRuntime: Process: $pkg|FATAL EXCEPTION.*|Unhandled Exception" "$out/logcat-$1.txt" | grep -E "$pkg|\( *$pid\)| $pid " >/dev/null # not -q: pipefail
}
# The system theme changes with the page open (I1.6): redrawn, no crash, the same process.
adb logcat -c
adb shell cmd uimode night yes >/dev/null; sleep 4
take_focus
adb exec-out screencap -p > "$out/first-page-dark.png" || true
adb shell cmd uimode night no >/dev/null; sleep 4
[ "$(adb shell pidof "$pkg" | tr -d '\r' || true)" = "$pid" ] || { echo "the app ended or restarted after a theme change"; exit 1; }
if crashed theme; then echo "crash after a theme change"; exit 1; fi
# The system "Back" on the root page: the app closes (its activity leaves the foreground), no crash.
take_focus
adb logcat -c
adb shell input keyevent KEYCODE_BACK; sleep 3
if adb shell dumpsys activity activities | tr -d '\r' | grep -E "(topResumedActivity|mResumedActivity|ResumedActivity).*$pkg" >/dev/null; then
  echo "Back on the root page did not close it"; exit 1
fi
if crashed back; then echo "crash after Back"; exit 1; fi
# I3.3: a new interval replaces the rotation job (15 min, then 1 h: exactly one each time), then back (test intent).
adb logcat -c
adb shell am start -n "$pkg/yydev.laterna.MainActivity" --es laterna.selftest jobs >/dev/null
for _ in $(seq 1 15); do adb logcat -d | grep -q "Laterna *: Jobs replace self-check" && break; sleep 2; done
dump_log "$out/logcat-jobs-replace.txt" "Jobs replace self-check"
grep -q "Laterna *: Jobs replace self-check ok" "$out/logcat-jobs-replace.txt" || { echo "no 'Jobs replace self-check ok' in logcat"; grep -E "Jobs replace self-check" "$out/logcat-jobs-replace.txt"; exit 1; }
adb shell input keyevent KEYCODE_BACK; sleep 2
# I3.8: the cache filled from the test stand-in (no account, no network), "Next" within 3 s (test intent).
adb logcat -c
adb shell am start -n "$pkg/yydev.laterna.MainActivity" --es laterna.selftest seed >/dev/null
for _ in $(seq 1 60); do adb logcat -d | grep -q "Laterna *: Seed self-check" && break; sleep 2; done
dump_log "$out/logcat-seed.txt" "Seed self-check"
grep -q "Laterna *: Seed self-check ok" "$out/logcat-seed.txt" || { echo "no 'Seed self-check ok' in logcat"; grep -E "Seed self-check" "$out/logcat-seed.txt"; exit 1; }
grep -E "Seed self-check" "$out/logcat-seed.txt" | tail -1 || true
# I3.4: the app's process gone (Home, then `am kill`; not force-stop, which cancels the jobs as Android's "Force stop"
# does), the forced rotation job changes the wallpaper (a new system wallpaper id); the sync job runs too.
adb shell input keyevent KEYCODE_HOME; sleep 2
adb shell am kill "$pkg" >/dev/null 2>&1 || true
sleep 2
[ -z "$(adb shell pidof "$pkg" | tr -d '\r' || true)" ] || echo "note: the process is still there after am kill"
adb logcat -c
adb shell cmd jobscheduler run -f "$pkg" 1 >/dev/null
for _ in $(seq 1 60); do adb logcat -d | grep -q "Laterna *: Rotation job:" && break; sleep 2; done
dump_log "$out/logcat-rotation.txt" "Rotation job:"
line=$(grep -E "Laterna *: Rotation job:" "$out/logcat-rotation.txt" | tail -1 || true)
echo "$line"
echo "$line" | grep -q "Rotation job: changed" || { echo "the rotation job did not change the wallpaper"; exit 1; }
# The process the system started for the job: the pages did not start there (no session opened, no sync; review I3).
if grep -qE "Laterna *: (Pages started|Background work scheduled)" "$out/logcat-rotation.txt"; then
  echo "the job's process started the pages or planned the jobs again"; exit 1
fi
ids=$(echo "$line" | sed -n 's/.*wallpaper id \(-\?[0-9]*\) -> \(-\?[0-9]*\).*/\1 \2/p')
set -- $ids
[ -n "${2:-}" ] && [ "$1" != "$2" ] || { echo "the system wallpaper id did not change ($ids)"; exit 1; }
adb logcat -c
adb shell cmd jobscheduler run -f "$pkg" 2 >/dev/null
for _ in $(seq 1 15); do adb logcat -d | grep -qE "Laterna *: .*Background sync" && break; sleep 2; done
dump_log "$out/logcat-jobs.txt" "Background sync"
grep -qE "Background sync" "$out/logcat-jobs.txt" || { echo "the sync job did not run"; exit 1; }
pid=$(adb shell pidof "$pkg" | tr -d '\r' || true)
if crashed jobs; then echo "crash in a background job"; exit 1; fi
# 0.3.6: «Працювати постійно» (off by default): the foreground service comes up, the alarm is planned, the alarm's one-off
# job runs, the screen off and on does not crash it and it stays, then it is turned off and goes.
adb logcat -c
adb shell am start -n "$pkg/yydev.laterna.MainActivity" --es laterna.selftest keepalive >/dev/null
for _ in $(seq 1 30); do adb logcat -d | grep -q "Laterna *: Keep alive self-check" && break; sleep 2; done
for _ in $(seq 1 30); do adb logcat -d | grep -q "Laterna *: Rotation-now job ran" && break; sleep 2; done
adb shell dumpsys activity services "$pkg" | tr -d '\r' > "$out/services.txt" || true
adb shell dumpsys alarm | tr -d '\r' > "$out/alarms.txt" || true
pid=$(adb shell pidof "$pkg" | tr -d '\r' || true)
adb shell input keyevent KEYCODE_HOME; sleep 1
adb shell input keyevent KEYCODE_SLEEP; sleep 3
adb shell input keyevent KEYCODE_WAKEUP; sleep 2
adb shell wm dismiss-keyguard || true
sleep 5
adb shell dumpsys activity services "$pkg" | tr -d '\r' > "$out/services-after.txt" || true
dump_log "$out/logcat-keepalive.txt" "Keep alive self-check"
grep -E "Keep alive self-check" "$out/logcat-keepalive.txt" | tail -1 || true
grep -q "Laterna *: Keep alive self-check ok" "$out/logcat-keepalive.txt" || { echo "no 'Keep alive self-check ok' in logcat"; exit 1; }
grep -q "Laterna *: Rotation-now job ran" "$out/logcat-keepalive.txt" || { echo "the alarm's one-off job did not run"; exit 1; }
grep -q "KeepAliveService" "$out/services.txt" && grep -q "isForeground=true" "$out/services.txt" || { echo "the keep-alive service is not in the foreground"; exit 1; }
# A pending alarm has its "tag=" (the statistics of past ones name the receiver too).
grep -qE "tag=.*RotationAlarmReceiver" "$out/alarms.txt" || { echo "no rotation alarm is planned"; exit 1; }
grep -q "KeepAliveService" "$out/services-after.txt" && grep -q "isForeground=true" "$out/services-after.txt" || { echo "the keep-alive service went after the screen was off and on"; exit 1; }
if crashed keepalive; then echo "crash with the keep-alive service"; exit 1; fi
# One shared UI: "Back" and a start — at once (the new activity is made before the old one is destroyed: it crashed on API
# 34–36) and after half a second (a person's pace). The app must be on screen both times, without another start. First the
# process and a crash, then the focus; the system's events are kept in the artifacts.
back_start() { # name, the pause between Back and the start
  adb logcat -c
  adb logcat -b events -c || true
  adb shell "input keyevent KEYCODE_BACK; sleep $2; am start -n $pkg/yydev.laterna.MainActivity" >/dev/null; sleep 5
  adb logcat -b events -d > "$out/events-$1.txt" || true
  adb shell dumpsys activity activities | tr -d '\r' > "$out/activities-$1.txt" || true
  if crashed "$1"; then echo "crash after Back and a start ($1)"; exit 1; fi
  [ "$(adb shell pidof "$pkg" | tr -d '\r' || true)" = "$pid" ] || { echo "the app ended or restarted after Back and a start ($1)"; exit 1; }
  take_focus || { echo "Laterna is not on screen after Back and a start ($1)"; exit 1; }
  adb exec-out screencap -p > "$out/screen-$1.png" || true
  python3 -I "$(dirname "$0")/check_apk.py" screen "$out/screen-$1.png" || { echo "an empty page after Back and a start ($1)"; exit 1; }
}
adb shell am start -n "$pkg/yydev.laterna.MainActivity" >/dev/null; sleep 3
take_focus
back_start at-once 0
back_start half-second 0.5
adb logcat -c
adb shell am start -n "$pkg/yydev.laterna.MainActivity" --es laterna.selftest keepalive-off >/dev/null
for _ in $(seq 1 30); do adb logcat -d | grep -q "Laterna *: Keep alive off self-check" && break; sleep 2; done
dump_log "$out/logcat-keepalive-off.txt" "Keep alive off self-check"
grep -q "Laterna *: Keep alive off self-check ok" "$out/logcat-keepalive-off.txt" || { echo "no 'Keep alive off self-check ok' in logcat"; grep -E "Keep alive off" "$out/logcat-keepalive-off.txt"; exit 1; }
adb shell input keyevent KEYCODE_HOME; sleep 1
# I4.3: the gallery over 1000 previews scrolls to the end, the process under the memory bound, "Back" view → grid → page.
adb logcat -c
adb shell am start -S -n "$pkg/yydev.laterna.MainActivity" --es laterna.selftest gallery >/dev/null
for _ in $(seq 1 150); do adb logcat -d | grep -q "Laterna *: Gallery self-check" && break; sleep 2; done
dump_log "$out/logcat-gallery.txt" "Gallery self-check"
grep -E "Gallery self-check" "$out/logcat-gallery.txt" | tail -1 || true
grep -q "Laterna *: Gallery self-check ok" "$out/logcat-gallery.txt" || { echo "no 'Gallery self-check ok' in logcat"; exit 1; }
pid=$(adb shell pidof "$pkg" | tr -d '\r' || true)
if crashed gallery; then echo "crash in the gallery"; exit 1; fi
adb shell input keyevent KEYCODE_HOME; sleep 1
# A huge image onto home, lock and both screens through the real setter (I3: scaled down, no out-of-memory).
adb logcat -c
adb shell am start -S -n "$pkg/yydev.laterna.MainActivity" --es laterna.selftest wallpaper >/dev/null
for _ in $(seq 1 90); do adb logcat -d | grep -q "Laterna *: Wallpaper self-check" && break; sleep 2; done
dump_log "$out/logcat-wallpaper.txt" "Wallpaper self-check"
grep -q "Laterna *: Wallpaper self-check ok" "$out/logcat-wallpaper.txt" || { echo "no 'Wallpaper self-check ok' in logcat"; grep -E "Wallpaper self-check" "$out/logcat-wallpaper.txt"; exit 1; }
pid=$(adb shell pidof "$pkg" | tr -d '\r' || true)
if crashed wallpaper; then echo "crash while setting a huge image"; exit 1; fi
# Stage 5 (T0.3): a phone stays in portrait when the system turns (Android 16 may ignore the lock only on large screens).
# The window manager's lock turns an emulator ("settings put user_rotation" alone did not, CI 03.12); review: the check
# first makes sure the lock took (mUserRotation), else a phone that never turned would pass.
user_rotation() { adb shell dumpsys window displays > "$out/.displays" 2>/dev/null || true; grep -m1 -oE "mUserRotation=ROTATION_[0-9]+" "$out/.displays" || echo "?"; }
adb shell am start -n "$pkg/yydev.laterna.MainActivity" >/dev/null; sleep 3
take_focus
rot=$(adb shell settings get system accelerometer_rotation | tr -d '\r')
adb shell settings put system accelerometer_rotation 0
adb shell cmd window user-rotation lock 1 >/dev/null 2>&1 || adb shell settings put system user_rotation 1; sleep 4
take_focus
turned=$(user_rotation)
adb exec-out screencap -p > "$out/phone-turned.png" || true
if crashed turned; then echo "crash after the system turned"; exit 1; fi
[ "$turned" = "mUserRotation=ROTATION_90" ] || { echo "the emulator did not take the lock ($turned)"; exit 1; }
python3 -I -c "import struct,sys; d=open(sys.argv[1],'rb').read(24); w,h=struct.unpack('>II',d[16:24]); print(f'phone turned: {w}x{h}'); sys.exit(0 if h>w else 1)" "$out/phone-turned.png" || { echo "the phone app turned to landscape"; exit 1; }
# Stage 5 (T1, review): a cold start with the phone held in landscape. The manifest asks for no orientation (a resource
# there is read without the screen's width — a tablet asked for portrait), the code asks for portrait before the window;
# the system's starting window may still be landscape for a moment (the compromise in DEVELOPMENT.md) — the first frame
# and the events are kept as facts, the app must end in portrait without a crash.
adb shell am force-stop "$pkg"; sleep 2
adb logcat -c; adb logcat -b events -c || true
adb shell am start -W -n "$pkg/yydev.laterna.MainActivity" > "$out/phone-cold-start.txt" || true; sleep 1
adb exec-out screencap -p > "$out/phone-cold-first.png" || true
sleep 8
take_focus
adb exec-out screencap -p > "$out/phone-cold-later.png" || true
adb logcat -b events -d | grep -E "wm_set_requested_orientation|wm_create_activity|wm_restart_activity" > "$out/phone-cold-events.txt" || true
pid=$(adb shell pidof "$pkg" | tr -d '\r' || true)
if crashed phone-cold; then echo "crash on a cold start in landscape"; exit 1; fi
adb shell cmd window user-rotation lock 0 >/dev/null 2>&1 || adb shell settings put system user_rotation 0
adb shell settings put system accelerometer_rotation "${rot:-1}"
cat "$out/phone-cold-events.txt"
python3 -I -c "import struct,sys
def size(p):
    d=open(p,'rb').read(24); return struct.unpack('>II',d[16:24])
(fw,fh),(lw,lh)=size(sys.argv[1]),size(sys.argv[2]); print(f'phone cold in landscape: first {fw}x{fh}, later {lw}x{lh}')
sys.exit(0 if lh>lw else 1)" "$out/phone-cold-first.png" "$out/phone-cold-later.png" || { echo "a phone started in landscape stayed in landscape"; exit 1; }
rm -f "$out/.displays"
echo "smoke ok: pid $pid"

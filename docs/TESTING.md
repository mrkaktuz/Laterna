# Manual testing

## Stage 5 — tablets (T0–T1), by hand

On the owner's tablet (Android 14) with a test APK of the `stage5-tablets` work, or on an emulator with the profile
`pixel_tablet` (`tools/android-tablet.sh <apk> <out>` takes the facts by itself):
1. Open Laterna holding the tablet in landscape: it opens in landscape (a portrait frame first is the open question of
   the plan — note it).
2. Turn it: the app turns within a second; the tab, an open page or sheet and typed text stay.
3. Lock the rotation in the shade and turn: the app does not turn.
4. A split screen with another app, then full screen again: no jump to portrait and back.
5. On a phone: the app stays in portrait whatever the system does.

Automated tests cover Core, Telegram mapping and UI texts on Linux/Windows/macOS, and the Windows platform code on
Windows Server 2022/2025. Real desktops (Windows 11; Windows 10 is not available to the owner, CI only) are checked by
hand with these lists. Build: CI artifact `Laterna-test-win-x64` (Laterna keys built in; start `Laterna.exe` directly), or
`Laterna-test-win-x64-nokeys` started with `TWP_API_ID` / `TWP_API_HASH` set, or a pre-release tag. Moving from a session
made with other keys (e.g. your own keys set in the environment) asks for a new sign-in; remove the old device in Telegram. Use a separate test Telegram account.

Report: Windows version (winver), monitors, result per step ("ok" or what went wrong).

## Stage 1 — I3: sign-in, first wallpaper, tray

Start from a clean profile: close Laterna, delete `%LocalAppData%\Laterna`.

1. Start Laterna. A tray icon and the sign-in window appear: "Laterna" + tagline, a QR code, 3 steps, at the bottom the privacy
   line and "Unofficial app, not affiliated with Telegram…". The bar under the QR shrinks; leave it for 2–3 min:
   new codes replace the old ones without an empty frame.
2. Scan with the test account. If a cloud password is on: "Back to QR code" → a new QR appears; scan again; type a wrong
   password → "Wrong password…", the typed text stays and is selected; type the right one → signed in. Screen "Setting your first wallpaper" with 3 steps, then within 2 min the wallpaper is set
   and the window shows its preview, "Wallpaper is set" and the interval (every 30 min).
3. "Got it" hides the window; the app stays in the tray. Left click on the icon opens the window again.
4. Close the window with × *before* signing in (fresh profile): Laterna stays in the tray, the icon has a red dot, the first
   menu line is "Please sign in again", there is "Sign in…". Left click opens the sign-in window; after signing in, a
   left click opens the "What to show" window (I4).
5. Tray menu (right click): "Next wallpaper" changes the wallpaper within 3 s; "Don't show this one" removes the
   current one and shows the next; "Refresh now" is greyed out while updating and offline; "Open folder" opens
   `%LocalAppData%\Laterna\cache`; "Settings…" opens "What to show" (I4); "About…" is greyed out until I5.
6. Turn off Wi-Fi **and other network adapters** (VPN, Hyper-V/WSL/Docker virtual adapters keep Windows "online"): within 5 s the icon turns grey (offline) and the first line is "Offline — showing saved ones", no
   dialogs; wallpapers keep changing on schedule. Wi-Fi on: within 15 s the icon shows the sync dot, then normal.
7. Switch the taskbar theme (Settings → Personalization → Colors → Windows mode light/dark): the tray icon follows
   within 15 s without a restart.
8. "Sign out of Telegram…" → confirmation → "Signing out…" (the window cannot be closed) → sign-in window with the
   banner "You're signed out…"; the device disappears from Telegram → Devices. Repeat offline: banner about ending the
   session in Devices. Repeat once more with the sign-in window still open on "Wallpaper is set": it switches to a QR.
9. Sign in again, then end the Laterna session from the phone (Devices → Terminate). Within 10 minutes (or right after
   "Refresh now") the icon shows the red dot, the first line is "Please sign in again"; left click → sign-in window with
   the banner "The session was ended in Telegram…".
10. Second `Laterna.exe` while one runs → nothing new appears. Tray → "Quit" ends the process.
11. `-nokeys` build only (skip with `Laterna-test-win-x64`). Without `TWP_API_ID`/`TWP_API_HASH`: the window says the build has no Telegram API keys; no crash.
12. Log `%LocalAppData%\Laterna\logs\laterna.log`: no `ERROR` lines, no phone number, password or password hint ("[hint hidden]"), key values (the line
    `Telegram API keys: BuiltIn|Environment|Custom|none` names only the level and is expected), `token=` values or
    `C:\Users\<name>`.
13. Switch the Windows display language uk ↔ en (or set it in settings later): texts follow; "1 шпалера / 2 шпалери /
    5 шпалер" in the tray status.

## Stage 1 — I4: "What to show"

Signed in with the test account. Open the window with a left click on the tray icon.

1. The window opens: status card (thumbnail, "Updated at …", "N wallpapers in rotation", Next), Channel, What to
   take (3 choices), Change every (5 segments), Desktop only, Start with Windows, Advanced (collapsed), Cancel/Save.
   Resize to 400×520 (Ukrainian): no button or segment text is cut; "Next" shows only its icon when narrow.
2. Esc closes without saving; Enter saves.
3. Selected images with nothing ticked → Save: "Tick images in the gallery." under the mode, the focus on "Gallery",
   settings are not saved (0.2.0: post links are gone; ticks — steps 9–10).
4. By a word: `zzzzqq` → Save → settings saved, the wallpaper stays; tray status "Nothing found for «zzzzqq»", icon
   normal; reopening the window shows the yellow "Nothing found…" banner. A real word (e.g. a word from a recent
   caption) → images from those posts.
5. Channel `nonexistentchannel1234` → "Channel @… not found or it's private", not saved. Back to `vizualhub`.
6. Change every 15 min → Save → the wallpaper changes after 15 ± 1 min.
7. Start with Windows on → restart Windows (or sign out of Windows and back) → Laterna is in the tray. Off → it does not
   start. (Check it with `Laterna-test-win-x64`: the built-in keys are used. The `-nokeys` build started by Windows sees
   `TWP_API_ID` / `TWP_API_HASH` only if they are set in the user's environment, not in a start script.)
8. Advanced → Language English → Save: the tray menu is in English at once; opening the window again shows
   English. Back to "System default".
9. Advanced → Cache limit 1 GB → Save → after a sync "x of 1 GB used", x ≤ 1.

Steps 11 and 18 and the keys part of step 10 apply only to a build with `-p:TwpOwnKeys=true` (normal builds have no
"Your own API keys"; check instead that Advanced has no such fields). A `keys.dat` left by an older build is ignored
(log: "keys.dat ignored in this build"); a session made with those keys then needs a new QR sign-in, and the old
session has to be ended in Telegram → Devices.

10. Advanced → Your own API keys: `12a` / `short` → "api_id is digits only, api_hash is 32 characters." with only the
    wrong field red, not saved. Several errors at once (bad channel `bad channel!` + Selected posts `nope` + bad keys)
    → all three errors are shown, the first field is focused.
11. Valid own keys (your own api_id / api_hash from my.telegram.org): while typing the yellow "After you save new keys, you'll need to sign in
    again." appears; Save → the current session ends (gone from Devices) and the sign-in window shows a QR with the
    "After changing the keys you need to sign in again." banner. Sign in again. (With the `-nokeys` build and the
    same keys as in the environment variables no new sign-in is needed.)
12. Advanced → Sign out of Telegram → the confirmation opens over the settings window; after "Sign out" the settings
    window closes and the sign-in window shows the banner. A tray click while that window is open keeps the banner;
    after closing the window it opens again without it (the news was shown).
13. Clear the "last N" or "Cache limit" number box and click elsewhere → the previous value comes back.
    Selected posts: the "Desktop only" switch is greyed out with "Not used for selected posts…".
14. Change the channel while offline → it is saved without a check; after the network is back the tray/status says
    whether it exists. While "Checking…" is shown, Cancel/Esc stops the check and nothing is saved.
15. Cache limit check (step 9) needs more than 1 GB cached first: set "Latest" 1000 with a 2 GB limit, wait for the
    sync, then set 1 GB.
16. Language "System default" follows the Windows display language (switch it in Windows, restart Laterna).
17. On the laptop screen the window fits (it is never taller than 90 % of the screen); it can be resized.
18. Unreadable own keys (only with own keys saved, step 11): quit Laterna, replace `%LocalAppData%\Laterna\keys.dat` with
    any small file, start → "Couldn't read your API keys" with "Try again" and "Forget my keys and sign in again", no
    QR by itself, `session.dat` still there. Put the original keys.dat back → "Try again" → signed in without a QR.
    (Or "Forget…" → a QR; end the old session in Devices.)
19. Log: no `ERROR` lines.

## Stage 1 — I5: About, notices, privacy, masked keys

1. Tray → "About Laterna…" (also before signing in) and Settings → Advanced → "About Laterna": one window 440×600, not
   resizable; header, "Version 0.0.1-test.N" (no commit hash), the "unofficial app" notice, five rows.
2. "Source on GitHub", "Bugs and ideas", "Privacy policy", "License" open the browser (repository, Discussions,
   PRIVACY.md, LICENSE on main; LICENSE is 404 until I6, and the private repository asks to sign in to GitHub).
3. "Third-party libraries" → the list (Avalonia, WTelegramClient, QRCoder, SkiaSharp, …, Lucide, Inter, .NET runtime)
   scrolls inside the box with the mouse wheel and keys; "Back" and Esc return; Esc on the main page closes.
4. Delete THIRD-PARTY-NOTICES.txt next to Laterna.exe → the built-in copy is shown (same text).
5. Language English → reopen About: English texts.
6. Log: no `ERROR`; `Telegram API keys: BuiltIn` with the `Laterna-test-win-x64` build.
8. While a wallpaper is being set (click "Next" on a huge post, e.g. post 77, 35 MB): "Next" in "What to show" is
   inactive with a spinner, "Next wallpaper" / "Don't show this" in the tray are grey; both come back when it is set.
   A quick double click gives one change.
7. Unfinished sign-in: sign out, let the QR show, quit Laterna from the tray → in `%LocalAppData%\Laterna` there is
   `session.pending.dat` but no `session.dat`; start Laterna → the sign-in window (no "session ended" error in the log,
   no AUTH_KEY_UNREGISTERED), `session.pending.dat` is gone. Sign in → `session.dat` appears, no `.pending` file.

Not covered yet: a content-protected channel (needs a test channel created on the test account and deleted afterwards).

Deferred to the first public release: content-protected channel, clean Windows Sandbox, several monitors (external +
laptop screen).

## Stage 2 — final run

One manual run on the installed rc (`v0.2.0-rc.N`, private draft pre-release), about 45 minutes; everything else is
covered by automatic checks (docs/DEVELOPMENT.md "UI checks", CI). Found problems are fixed in the next rc, and then
only the affected steps are repeated. Write the result at the end (date, rc, Windows build, monitors).

Prepare: the rc zip from the draft release (check its `.sha256`); the laptop with Windows 11 and an external monitor;
Windows Sandbox for steps 19–20; the phone with Telegram (the test account).

**Upgrade and sign-in**
1. Quit 0.1.0, put the rc's `Laterna.exe` over it in `%LocalAppData%\Programs\Laterna` (keep `%LocalAppData%\Laterna`), start it:
   still signed in, the same channel is the one in the list (`settings.json` gets `channels`, `channel` = the first),
   the wallpaper rotation goes on. (I3)
2. Sign out, sign in again: the QR in the dark theme at 100 % and at 125 % scaling scans at once (the white card is its
   quiet zone). (I1)
3. The system window frame, the tray menu (status, Next…, Quit) and the notices font in About → Third-party libraries
   (Consolas/Cascadia) look right. (I1)

**What to show**
4. Hover "Next": the tooltip shows the preview, and "Next" then sets exactly that image. (I2)
5. Interval "Custom…" 1 min for a few minutes: one change a minute, no backlog after a big image; back to 30 min. (I2)
6. Each wallpaper position (Fill … Span): Save re-lays the current wallpaper at once. (I2)
7. Add a second real channel, Save: wallpapers come from both; the gallery has two tabs. (I3)
8. Add a channel that does not exist: its row says so and Save is blocked until it is removed. Wi-Fi off, add a channel:
   "No connection — I'll check it when you save"; Wi-Fi on, Save checks it. (I3)

**Gallery**
9. Gallery on @vizualhub: scroll a few hundred images down — thumbnails come in, Laterna's memory in Task Manager stays
   flat. (I4)
10. Tick 3, switch to "Selected images", Save: only those 3 rotate. (I4)
11. Open an old image large: progress in MB; close it halfway — no `.part` left in `%LocalAppData%\Laterna\cache`. Open
    it again to the end: it is sharp. (I4)
12. Tray "Don't show this" on a ticked image: its tick is gone in the open gallery and it is marked "hidden"; tick it
    again: it is shown again. (I4)

**Updates (private repository: GitHub answers 404, that is "no releases")**
13. About shows "This is the latest version." a minute after start; no ERROR in `logs\laterna.log`. (I5)
14. Advanced → "Update automatically" off, Save: About says "Automatic updates are off."; turn it on again. (I5)

**Two monitors** (deferred from stage 1)
15. With the external monitor: Fill shows the same image on both; Span stretches one image across both; unplug the
    monitor: the wallpaper is set again correctly at the next change.

**Offline and sleep**
16. Wi-Fi off for 2 minutes: the tray says offline at once, the rotation goes on from the cache; Wi-Fi on: it syncs.
17. Sleep the laptop for ≥ 1 interval and wake it: exactly one change, then the count starts again.

**Start with Windows**
18. Turn "Start with Windows" on, reboot: Laterna starts in the tray, signed in.

**Clean machine** (deferred from stage 1)
19. Remove nothing from the laptop; in Windows Sandbox (a clean Windows): unpack the rc zip, start `Laterna.exe`:
    SmartScreen "More info → Run anyway", the sign-in QR appears; scan it, the first wallpaper comes within a couple of
    minutes. Then "Sign out of Telegram": the device disappears from Telegram → Settings → Devices.
20. In the Sandbox: About → links open in the browser; Third-party libraries shows the notices.

**Done**
21. Back on the laptop: `logs\laterna.log` has no ERROR lines from this run (WARN for the steps with Wi-Fi off is fine).

Steps for the public rc (after the repository is public): an older rc in `%LocalAppData%\Programs\Laterna` finds the
newer one (About shows "will be installed on the next start"), the tray item "Update to … and restart" restarts into
it; `Laterna.old.exe` and `update\Laterna-*.exe` are gone after a minute; `LICENSE.txt` and `THIRD-PARTY-NOTICES.txt` are the new ones. (I5)

Result, rc.2 (26.11.2026, Windows 11 Pro 26H2 / 10.0.26300, laptop + external monitor): steps 1–16, 18 and 21 passed;
17 (sleep) left for everyday use; 19–20 skipped (Windows Sandbox failed to start on this laptop, 0x80070020 — not a Laterna
problem; the clean first start was seen with 0.1.0). Found and planned for rc.3: list item text not centred in the
wallpaper position drop-down, the corners of the custom interval field, no "updating" state in the window card and the
tray icon, the 1-minute interval taking ~75 s, a noisy library warning after a reconnect; and new: a default list of
five channels, post links removed (selection only by ticks in the gallery), gallery tabs with channel names and
avatars, select all / none / invert, filters by orientation and screen size, arrows when the tabs do not fit.

## Stage 2 — rc.3: repeat of changed steps

About 25 minutes, on the laptop where rc.2 is installed (steps numbered as in "Stage 2 — final run"). A failed step:
note it, the fix comes as rc.4 (private) and only that step is repeated.

1. (changed) rc.3 over rc.2: the sign-in is kept, the channel list is **the same** (not replaced by five), "What to
   take" is the same mode; in "Selected images" only the ticks rotate (old post links silently gone); "Set up" shows
   Landscape for "Latest" and "By word"; no errors. (Ф3, Ф4, Ф11)
5. "Custom…" 1 minute: 5 changes in 5 minutes by the clock (± 10 s), no queue after a big image. (Ф9)
9. + 10. (changed) Gallery: scroll a few hundred images with the "Portrait" filter on — memory stays flat; tick 3,
   choose "Selected images", Save — only these 3 rotate. (Ф4, Ф7)
16. (extended) Wi-Fi off for 2 minutes, then on: during the sync the window card says "Updating…" and the tray icon
   turns, then "Updated at …"; `laterna.log` has no library stack after the reconnect. (Ф1, Ф2, Ф10)
17. Sleep for ≥ 1 interval (with 1 minute: 2–3 minutes): exactly one change after waking. (Ф9)
21. `logs\laterna.log` has no ERROR lines from this run.

New steps:
- Н1 (Д1, Д2): open the "Wallpaper position" list at 100 % and 125 % — the texts are centred; the "Custom…" field —
  its corners are round, also when focused.
- Н2 (Ф5, Ф6, Ф8): the gallery tabs show the channels' titles and pictures; make the window narrow — an arrow appears
  on the side where tabs are hidden; on one tab "Select all" / "Invert" / "Clear all" (clearing 10 or more asks first).
- Н3 (Ф7): filters "Landscape", "Portrait", "4K and up" — what is shown changes, the ticks do not.
- Н4 (Ф3, careful with your data): quit Laterna, rename `%LocalAppData%\Laterna\settings.json` to `settings.json.bak` (do not
  delete it), start Laterna — the list has the five default channels, a wallpaper comes, the gallery has five tabs with
  pictures. Quit, delete the new `settings.json`, rename `.bak` back, start — your own settings are back.
- Н5 (Ф11): in "What to take" try the three modes and "Set up" for each: "Latest" → "Portrait", Save, "Next" a few
  times — portrait wallpapers; "Selected images" with nothing ticked → Save — the error under the list; "By word" →
  "Cancel" in the card — nothing changed. Put your own mode back.

Not repeated: 2, 3, 4, 6, 7, 8, 11, 12, 13, 14, 15, 18 (not touched); 19–20 (Sandbox) as for rc.2.

Result, rc.3 (26.11.2026, the same laptop): steps 1, 5, 9–10, 16, 17, 21 and Н1–Н5 passed. Found: the turning tray
icon during a sync should be the usual app mark with the turning arrows in a small badge at its bottom right (about a
quarter of the icon), not arrows alone — redrawn, rc.4 (private) repeats only step 16's tray icon check.

## Stage 3 — final run

On a phone with Android 13+ (plus Realme and Xiaomi phones for the vendor shells where marked) with
the rc APK from the draft Release. Up to 30 minutes, up to 15 steps; every increment adds its steps here.
Uninstall any test APK (`yydev.laterna.test`, "Laterna test") only if you want to — it installs next to the release one.

Moving from TWP to Laterna (first, in this order, so no orphan stays in Telegram → Devices):
0a. In TWP on the laptop: Advanced → Sign out of Telegram, turn off "Start with Windows", quit; delete the folder with
   `TWP.exe` and `%LocalAppData%\TWP`. On the phone in "TWP test": Sign out of Telegram, uninstall the app.
0b. Put the Laterna rc into `%LocalAppData%\Programs\Laterna`, sign in with the QR: Telegram → Devices shows
   "Laterna on Windows" and no "TWP on Windows". Turn on "Start with Windows", sign out of Windows and in: only Laterna
   starts; if its icon is in the hidden icons, drag it out (Windows remembers this per exe).
0c. The Laterna APK on the phone: the icon is labelled "Laterna test"; Telegram → Devices shows "Laterna on Android".

I1 — the phone pages (sign-in comes with I2: until then steps 3–6 need the I2 build):
1. Install, open: the system splash, then the first page; the page bar is below the status bar, nothing sits under the
   gesture bar (also with "three buttons" navigation in the system settings).
2. "About" (the info button): links open the browser; "Third-party libraries" shows the list; the system "Back" goes
   to About, then to the first page; "Back" on the first page closes Laterna.
3. Home: the card shows the time of the update, the count and a vertical thumbnail; "Next", "Hide", "Update" work; the
   four rows say what is set and open "What to show" at their block.
4. "What to show": "Set up" of "By word" — the keyboard opens, the field and "Done" stay above it; "Back" leaves the
   words as they were. Change something, swipe "Back" — Laterna asks; "Keep editing" stays, "Discard" goes home without
   saving. Switch the system theme (dark ↔ light) with the page open — it redraws, nothing is lost.
5. "Where to set" → "Lock screen", Save: the current image goes to the lock screen at once (the home screen keeps its
   own); "Both" puts it on both. (Realme, Xiaomi: the same; note it if the lock screen is not changed, and look in
   `laterna.log` that there is no "WallpaperManager did not set the image" when the wallpaper did change.)
6. Set another wallpaper with the system or another app, open Laterna: the card says the wallpaper is not from Laterna,
   "Hide" is inactive, the thumbnail is the placeholder; "Next" sets one of Laterna's again.

I2 — sign-in by phone number (the test APK from CI; a test account or your own):
7. (I2.1, the probe, ≤ 10 min) On the sign-in page of the **test** APK press "tg://login (I2.1)": Telegram on this
   phone opens. Note what it does: (a) asks to confirm the sign-in and Laterna signs in (with a cloud password Laterna stops at
   "password asked" — that also counts as accepted), (b) refuses, says to scan a QR code, or nothing. Tell the result;
   `laterna.log` has a line "Probe tg://login: …".
8. Sign in with the number: the calling code of your SIM is there; paste a number from the clipboard — it is cleaned;
   "Next" → the code comes to the Telegram app (or SMS); "Paste" pastes it from the clipboard and signs in; with a
   cloud password — the password page. Then the first-wallpaper page, then home.
9. Recents (the app switcher) while the code page is open: the page is blank in the preview (no number or code).
10. Advanced → Sign out of Telegram → the sign-in page with "You signed out" and the session gone from Telegram →
   Devices.

I3 — wallpapers in the background (sign in again first):
11. "Both", interval 15 min, Save, close Laterna (swipe it away in Recents). After 30 min both screens have changed. Before
   the night note (or photograph) the wallpaper on screen; in the morning it is another one without Laterna having been
   opened (changes may pause while the phone sleeps). Restart the phone: the changes go on without opening Laterna.
12. Mobile data only (Wi-Fi off) for longer than "Check channels" (3 hours by default) since the last update: the home page says "Waiting for Wi-Fi to
   update the channels"; "Update" works and the note goes. Wi-Fi on: the automatic update comes within the check period.
13. Android settings → Apps → Laterna → Force stop: the wallpaper stops changing; open Laterna — it changes again.

I4 — the gallery on the phone:
14. What to show → Selected images → Set up: the gallery; three square columns; scroll a big channel to its end —
   smooth, no freeze. A long press ticks an image (no view opens), a tap on the circle unticks it.
15. The filter button: the sheet from below; "Portrait" — the grid changes at once, a dot on the button, a line
   "Portrait · Reset filters" over the grid; the system Back closes the sheet; "Reset filters" in the line clears it.
16. "⋮": Select all / Clear all / Invert and the note under them; Clear all with 10 or more asks first.
17. Tap an image: full screen on dark (status bar icons light), swipe left/right to the next/previous; "Select" at the
   bottom; Back closes the view, Back again the gallery; the ticks are on the What to show page.
18. (design review, I4) A long press, then a small move of the finger before releasing: the image is ticked, the view does not
   open, and the next tap on that tile opens it. In the view a vertical drag does not turn the image; a long caption
   wraps to 2 lines. A tap on the dimmed page closes the filter sheet. The "⋮" menu: a card with a thin border and
   rounded corners, full-width rows.

I5 — a new version (on public rc only: the private repository answers 404, so nothing is shown before the opening):
19. With rc.N installed and rc.N+1 published: within 3 hours (or at the next start) the home page shows "Version … is
   available"; Open — the release page in the browser; install the APK over the old one — settings and sign-in stay.
   × hides the banner; it comes back only for a newer version. About shows the same line with "Release page".

I7 — after rc.7 (the question shows only on a new installation: uninstall first, or Android settings → Apps → Laterna →
Storage → Clear data):
20. A new installation, sign in: the first page finds a picture and asks "Set this as your wallpaper?" with its preview and
   "Where to set" (Both chosen). Nothing on the phone has changed yet. Choose "Lock", "Set": the picture is on the lock
   screen only, then "Wallpaper set"; What to show → Where to set says "Lock". Clear data again, sign in, "Not now": home
   says "No wallpaper set yet", "Next" and "Hide" are inactive; wait past the interval — the wallpaper is still yours;
   "Set wallpaper" asks again. An update over rc.7 asks nothing.
21. What to show → "Download new pictures": "Wi-Fi only" (default) and "Any network", the text under the chosen one.
   "Any network", Save, mobile data only for longer than the check period: no "Waiting for Wi-Fi" note, new pictures come by
   themselves. Back to "Wi-Fi only": the note comes back as in step 12.


## 0.3.2-dev — run (Android, ≤ 30 min)

Two passes: **A** — a clean install (uninstall first; note the time the first load takes, Wi-Fi or mobile data);
**B** — 0.3.2-dev over 0.3.1-dev by the self-update (if a second phone or before A).

**A. Clean install**
1. Sign in. "Getting Laterna ready": each channel with "N of 50" and a thin bar, then "done"; under the bar "Channels
   ready: K of M · size"; the text says the rest downloads in the background. No «Перша шпалера» page anywhere.
2. The tour starts when every channel is ready (or cannot be read). «Пропустити тур» is whole (not «Пропу»).
3. Every step's card first says what this is and why, then what to tap. Step 1: after adding vizualhub the card shows
   "Taking the first pictures from @vizualhub: N of 50" with a bar, then **Next**. The card never jumps to a corner.
4. In «Нова добірка» (steps 2, 3) no keyboard opens; the card is above the sheet, open, and covers nothing of it; the
   text names the button as it reads («Далі» / «Вибрати картинки»). Tap the name field: the card folds into one line
   while the keyboard is open.
5. The rule, «Вибрати», «Спосіб установки», «Головний екран», «Екран блокування»: the card is at the top, open, with its
   list; the page / sheet starts under it. Home must be "every hour" (the list says so); the lock screen's text names an
   interval different from Home's.
6. After step 5 both screens get a picture by themselves (no «▷|»); until then the card says «Готую першу картинку…»
   without "next at".
7. A banner "Downloading pictures · N of M · @channel" on Wallpapers, Channels and Mixes; × hides it until the download
   ends (or a restart). On mobile data with "Wi-Fi only": "Waiting for Wi-Fi".
8. A channel's page while downloading: no freezes; the view shows a sharp picture; a tap on a side picture moves, a tap
   or a hold on the middle opens the whole screen. Albums: hold two albums → the choosing bar shows them; switch to
   «Кожна» → the same ticks; × clears.
9. Channel → Mixes tab → Channels tab: the list, not the channel. The albums toggle's frame is round; the
   "not downloaded" arrow is centred; the filter shows once.
10. Settings → Diagnostics → **Start from scratch** → **Skip the tour** → @vizualhub is not added (only a new install's
    skipped tour adds it). If anything froze: **Save log** (a line "The UI did not answer for N s (…)").

**Not covered by the automatic tests — check these by hand:** a channel's page while pictures download (no freeze, steps
8); the view of a picture not downloaded yet (sharp after a moment, an indicator meanwhile); albums → «Кожна» keeps the
choice (step 8); the tour's card never jumps (step 3).

**B. Over 0.3.1-dev**
1. Data stay; each channel's index is 500 (older pictures removed); the cache limit stays as it was (change it in
   Settings if wanted); the background download starts on Wi-Fi.

## 0.3.1-dev — run (Android)

Two passes: **A** — a clean install (uninstall Laterna first); **B** — 0.3.1-dev over 0.3.0-dev (do not uninstall).

**A. Clean install**
1. Sign in. A page "Getting Laterna ready" lists the four channels (asichakdesign, interfacexforge, wallpapers,
   androidwalls) with "looking… / done / waiting", a bar and "Pictures found: N"; no bottom bar, no gear, no buttons.
   Turn on airplane mode here: "No connection" with **Try again** and **Sign out of Telegram**.
2. As soon as one channel is done: "Let's set it up together" — **Start** / **Skip the tour**. **Skip the tour** asks
   (the safe button has the focus), **Back to the tour** returns.
3. **Start.** Step 1: only the **Channels** tab works (taps elsewhere do nothing); **Add channel**; type another name
   → "This step needs @vizualhub", **Add** saves nothing; type vizualhub → added → **Next**.
4. Step 2 «Чорно-білі»: **Mixes** → **New mix** → the name is filled in, «Нові» → **Next**. On the rule the card at the
   bottom lists 5 items; tap **Create** with something wrong (e.g. 4 from each) — nothing is made, the card names the
   field; fix it (5 each, portrait, colour only black & white, one channel "skip") → the mix page opens.
5. Step 3 «Вибрані»: **New mix** → «Вибрати» → **Pick pictures**; tick pictures in two channels (the chips show the
   counts; **Orientation → Portrait** hides the rest); with 2 or with a landscape one **Done** is refused with the reason.
6. Step 4: on «Вибрані» **Placement** → **Fit**. Step 5: **Wallpapers** → home **Set up** → «Вибрані», random, hourly →
   **Done**; lock **Set up** → «Чорно-білі», newest first, 3 h (the same mix/order/interval as home is refused).
7. Step 6 "All done!" → the bottom bar and the gear appear; both screens change. Kill the app in the middle of a second
   try (Settings → **Take the tour again**) — the next start goes on from that step.
8. Channels: a channel's row shows "Indexing… N found" for a while, then nothing; its page filters by **Colour ▾**,
   **Orientation ▾** and **Albums / Each** over the whole channel; scrolling past the index shows "Older posts from
   Telegram below". Word hints under "By word" in a rule and in "Per channel" (a tap adds a word, no keyboard).
9. After the tour and a sync: the card "Get notified?" on Wallpapers (once). **Turn on** → Android asks. With new posts
   in a channel and Laterna in the background: one "New wallpapers" notification; a tap opens Wallpapers. On the lock
   screen it shows "Laterna" only when Android hides notification content.
10. Settings → **Storage**: pictures and index sizes; **Clear cache** asks with the size, the screens keep their
    pictures. Diagnostics (5 taps on the title) → **Start from scratch** → like a new install, still signed in, the tour.
11. **Save** on a picture: the original lands in Photos (Pictures/Laterna) with the original's size.

**B. Over 0.3.0-dev**
1. No tour; the three former built-in mixes are own ones (same names, content, screens), any can be renamed and
   deleted; the channels stay (vizualhub included).
2. Over the next minutes the cache shrinks (master copies), Settings → Storage shows less; pictures look the same.
3. No "New wallpapers" notification for the first sync after the update.

## 0.3.0-dev — run (Android, a clean install)

Uninstall the previous Laterna first (0.3.0 starts clean). Use a test account with 2–3 wallpaper channels, one of them
with black-and-white pictures.

1. Sign in. The **Wallpapers** tab opens: the start card ("Laterna sets wallpapers from Telegram channels") with **Start**
   greyed out, "Downloading the first pictures… m of n" and a bar; both screen cards say "Not set up yet".
2. After the first pictures: "Looking for black-and-white pictures for the lock screen… m of 2". When two are there,
   the sheet **Let's start with two mixes** opens by itself (once): the home screen — «Нове з каналів», the lock screen —
   «Чорно-білі», each with four small pictures and a switch; "How often" 3 h. Without black-and-white pictures in the
   channels the sheet has the home screen only.
3. **Not now** → the card stays, **Start** opens the sheet again (it does not open by itself any more, also after a
   restart). **Set** → both screens get a picture within a few seconds; a 3-step tour (the home screen's card, Mixes,
   Channels) follows once.
4. Each card: the picture with the icons (home) or the time and date (lock), the mix, "every 3 h · random · next at
   HH:MM", "Up next:" with three small pictures, Back / Pause / Next. **Next** sets what the first small picture showed;
   **Back** returns; **Pause** → "Paused" and a play button; the time does not change while paused.
5. **Change** on the home screen: "Mixes" field → the picker (1–5; the last tick cannot go, a sixth is greyed out);
   two mixes → the card says "Нове з каналів and 1 more", "Mixes take turns." under the order. "One picture" → the
   picture stays, **Bring back mix «…»** returns the mixes. On the lock screen: "Like home" (the home screen's picture
   at once and with every change), "Off" (a grey placeholder; Laterna does not touch it).
6. Tabs: Channels / Mixes / Wallpapers keep their pages when switched; "Back" on the root of Channels or Mixes goes to
   Wallpapers, on Wallpapers it leaves the app (wallpapers keep changing). The gear opens the settings without the
   bottom bar. A channel that is not found puts a red dot on **Channels** and a banner on Wallpapers that opens it.
7. A newer 0.3.x-dev release: the banner **Update**; the bar while downloading; the first time Android's permission
   sheet ("Allow Laterna to update", both buttons fully readable → the system's setting) and, back in the app with it,
   the system's install dialog. "Not now" there, or cancelling the system's dialog: the banner still offers **Update**
   (no new download).
8. Set a wallpaper on the lock screen from another app (Gallery → Set as wallpaper): the lock card says "Not from
   Laterna" with a placeholder; **Next** on it puts Laterna's back and the note goes.
9. **Mixes**: the three built-in ones with counts and "On home" / "On lock"; **New mix** → name (empty / taken / too
   long say so) → "By rule" → the rule (some channels, black and white, "Under the rule now: N") → **Create**; "Empty"
   → an empty page with its hint. ⋮ → Rename / Delete (the question names the screens that lose it). A mix's page:
   **Colour** → black and white only; Landscape → none ("Reset"); **Way of placing** → Fit: the screen that shows a
   picture of this mix changes its placing at once.
10. A tile → the view: swipe / tap the sides; holding the picture opens it on the whole screen; nothing changes on the
    phone. **Set…** → Home: the warning names the mix; **Set** → one picture, a toast, the hint under the view is gone
    from now on; the home card offers "Bring back mix «…»". **To mix** → tick "Favourites" (and untick). **More** →
    Remove → "Undo" in the toast brings it back; **Don't show again** asks first, then it is gone from every mix and
    screen.
11. **Channels**: each row says "N pictures in M mixes" (or "Not in mixes yet"); a broken channel says why and has a
    red dot on the tab. A channel's page: the hint "Hold a picture to choose several" (until the first time); a tap on
    a picture → its menu (View / Set… / Add to mix… / Save / Don't show again); pictures in a mix have a small pill.
    Hold a picture → "Chosen: 1", tick more, ⋮ → all / none / invert; **Add to mix… (n)** → tick two mixes → **Add**
    → "Added to mixes: 2" with Undo. **Delete** says how many pictures leave how many mixes (the only channel: off).
12. Editing mixes (ticks, rules, names) many times in a row: no "Looking for new posts" each time, no FLOOD.
13. Settings (gear): no "Wallpapers" group; **Show tips again** → the tour and the hints come back. Five taps on the
    title → Diagnostics: **Update channel** stable / beta / dev (a toast; the next version of that channel is offered).

## Stage 4 — run

On the phone with the rc APK (uninstall or "Clear data" first: settings are not carried over), and briefly on Windows.

I3 — the player and the settings:
1. Home: the big current picture over its own blurred colours, the previous one on the left and the next one on the
   right, "In the mix: N" and "Next at HH:MM". Tap the right one: it becomes the current one; tap the left one: back.
   Tap Back several times, then Next: it goes forward through the same pictures before a new one comes.
2. Tap the current picture: "Paused" on it and at the top; wait past the interval (also with Laterna closed) — the
   wallpaper does not change; Back / Next still work. Tap again: "Next at" is a whole interval from now.
3. Hold any thumbnail: it opens on the whole screen with "@channel · post N"; a touch or Back closes it. A swipe that
   starts on a thumbnail scrolls the page and changes nothing.
4. The gear: Settings in three groups (Wallpapers, Downloads, App). "Check channels" 1 h, Save; Theme Dark, Save — the
   app turns dark at once; Theme System follows the phone again. Back with a change asks first.
5. Nowhere on the home page or in Settings does the word "rotation" / «ротація» appear.

I4–I6 — channels, albums, sign-in, tour:
6. Home → a channel's sliders: its page. "Newest" 10 → 20: twenty pictures in its gallery get a frame and a check, the
   rest dim, "Marked what I take: 20" over the grid; Save — the count under the bar and on the home page follow. "By
   word": type a word — the marks follow a moment later. "Selected" without a tick: Save says to tick one.
7. In the gallery, an album (a stack with a number): its tick ticks all of it; untick one inside (tap the album) — the
   stack shows "1/2". "Each" shows every picture on its own.
8. The trash of a channel asks first; the last channel cannot be removed. "Add channel": a sheet over the keyboard; a
   wrong name says so; a good one appears at the end with "Newest 10".
9. Sign out, sign in again: "Why sign in?" is closed; a tap opens the four lines and "Code on GitHub" (opens the browser).
10. After a clean install: after the first wallpaper's question the tour shows three tips (player, channels, gear);
    "Skip" closes it; it does not come back after a restart.

## Stage 4 — rc.13

On both phones, over rc.12; about 10 minutes. Save the log afterwards (Settings → 5 taps on the title → Save log).

1. Open the app on the home page and wait about 20 s (the pictures of the mix get their small copies).
2. Next ×5 with large pictures (@androidwalls): each change about a second at most; in the log "Wallpaper set from its
   ready file" and "Player change" ≤ 1000 ms; no "Player thumbnail decoded" over 300 ms.
3. Quick taps on Next / Back and a swipe: not worse than rc.12; no picture stuck on "Preparing…".
4. Settings → How to fit → Fit, then Fill: the wallpaper is set again within about 1.5 s each time.
5. Settings → About: "© 2026 YYdev" at the bottom (not on "Third-party licenses").

## Stage 4 — rc.12

Install rc.12 over rc.11 (settings stay); about 15 minutes.

1. Home: the channel rows have a chevron and no buttons; a tap anywhere on a row opens the channel's page.
2. A channel's page: under the bar "@name" and "N in the mix" once (with "· K hidden" when you hid some); in "Selected"
   no "Selected: N" line. **Remove** asks; removing goes back home without that row. With one channel it is off and
   says why.
3. **Take from this channel** off: the modes grey out, the gallery has no ticks or marks; home: the row says "Turned
   off", its count is 0; **Update** does not check it. On again: the same mode and words as before. All off: the player
   says so.
4. "By word": an empty field or "#" — "No words yet…", the grid plain; a word with matches — "Matches are ticked below";
   a word without — the yellow banner. The pills under the field show without tapping into it; a tap adds the word
   and no keyboard opens. A channel without captions says so and has no pills.
5. An album: "Select the whole album", then take a tick off by hand — the chip is no longer "all". ⋮ → Clear all: no
   album keeps a tick. The ⋮ menu's note wraps on several lines.
6. Settings → **How to fit**: Fill / Fit / Stretch apply at once; with a landscape picture: Fill shows its middle on the
   home screen (not the left edge), Fit — all of it over a blurred copy, Stretch — pulled to the screen; the current
   picture in the player looks the same.

## Stage 4 — rc.11

1. Settings → About: tap the version number. The line under it shows "Checking for updates…", then "This is the latest version." (or
   the newer one). While a newer version is already shown, the line stays as it is during the check. With "Update
   automatically" off, the tap does nothing; taps more often than every 30 s check once.
2. No band at the top: set several wallpapers in a row (Next, Back, the swipe), go to a channel's page and back; the
   status bar's own height only, on every page. If a band shows: Settings → 5 taps on the title → Save log.
3. Refresh on the home page: while a channel says "Looking for new posts", its thin bar runs left to right.
4. A very large picture (tens of MB, e.g. 3788×8192): Next / Back to it — "Setting…" for about a second, not five.

## Stage 4 — rc.10: what changed after the run of rc.9

On the phone, install rc.10 over rc.9 (settings and sign-in stay); about 15 minutes.

1. Home: the tour shows again (4 steps: the pictures, the current one, the channels, the gear); "Skip" closes it.
2. Only the channels' list scrolls, the player stays; there is no empty band under the status bar on any page (home,
   a channel's page, settings), also after minimizing and opening the app, after the whole-screen view and the keyboard.
3. Swipe left over the pictures: the right one grows to the middle and becomes the current one (= Next); right = Back;
   a short swipe changes nothing. While the phone sets the wallpaper, "Setting…" is on the current picture.
4. The crossed eye on the current picture asks; "Cancel" keeps it, "Don't show again" hides it and sets the next one.
   Paused: "Paused" only in the count line, not on the picture.
5. Change the theme and the language in Settings: the three pictures are still there; there is no Save, the page stays.
6. Every channel has its photo (the ones that have one in Telegram), also after opening a channel's page and coming back.
7. A channel's page: the first time, its own tour (4 steps). "By word": type a word — the keyboard stays open; the
   marks follow, and the channel's number on the home page changes a second after the last letter. "Selected" with no
   tick: "Nothing selected…", the channel gives 0; ⋮ → "Clear all" clears every tick of the channel. A tap on a tile
   does not light the whole row. With a filter on, its line is under "Albums / Each".
8. "Newest" / "By word": the marks of what will be taken are top right, like the ticks of "Selected".
9. Settings: the corners of every segment group and of the number boxes are round; "Custom…" is not cut.
10. Five taps on "Settings" show "Diagnostics"; "Save log" saves a file where you choose; leaving the page hides it.
    If anything above looks wrong (the band at the top above all), send that file.

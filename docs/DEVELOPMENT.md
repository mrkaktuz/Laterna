# Development

## Old name / historical prefix

The app was called TWP while it was built; since 28.11.2026 it is **Laterna** (Android package `yydev.laterna`). What
people see says Laterna. What still says TWP, on purpose:
- the C# prefix `Twp` — namespaces, projects and folders `src/Twp.*`, `tests/Twp.*` (and so `twp.core` & co. in the
  `packages.lock.json` files), MSBuild properties (`TwpOwnKeys`, `TwpAndroidRelease`…), build constants (`TWP_TEST_APK`,
  `TWP_OWN_KEYS`, `TWP_UPDATE_TEST_FEED`), the theme `TwpTheme`: renaming ~220 files would gain nothing;
- the names of secrets and environment variables `TWP_API_*`, `TWP_ANDROID_*`, `TWP_UI_RENDERS`, `TWP_TREE_REV`: the
  secrets were entered by hand;
- the developers' local folders `~/.config/twp-live` (LiveCheck, not in the public tree) and `~/.local/share/twp-android`;
- the name of the private working repository (it is not the public one, `mrkaktuz/Laterna`).

No data migration: Laterna neither reads nor removes `%LocalAppData%\TWP` or the `TWP` value under Run, and TWP 0.1.0 /
0.2.0-rc do not update to Laterna (another source, other file names).

## Layout

| Project | What | Targets |
|---|---|---|
| `src/Twp.Core` | Platform-neutral logic: models, classification desktop/phone, channel names, image headers, encrypted session store, platform interfaces | net10.0 |
| `src/Twp.Telegram` | `ITelegramSource` on WTelegramClient (MTProto): QR login, channel history, original downloads | net10.0 |
| `src/Twp.App` | Shared Avalonia UI: sign-in, tray, sign-out; app controller; en/uk resources `Resources/Ui*.resx` | net10.0 |
| `src/Twp.Desktop` | Windows head: tray, DPAPI, wallpaper, autostart | net10.0-windows |
| `src/Twp.Android` | Android head (stage 3): one Activity, the phone pages of `Twp.App` (`PhoneUi`), Keystore, WallpaperManager | net10.0-android |
| `src/Shared` | built into both heads: the masked built-in API keys (`TwpKeys.targets`, `BuiltInKeys.cs`) | — |
| `tests/Twp.Core.Tests` | Core tests, run on Linux, Windows and macOS (macOS not required for a release) | net10.0 |
| `tests/Twp.App.Tests` | UI texts: plural forms, en/uk key parity, name rules | net10.0 |
| `tests/Twp.Telegram.Tests` | Mapping of Telegram objects (content protection, sizes) | net10.0 |
| `tests/Twp.Desktop.Tests` | Windows platform tests | net10.0-windows |

An iOS head will be added as `src/Twp.iOS` on top of `Twp.App`. The windows of Windows and the pages of a phone share
their content: `SettingsView`, `AboutView` and `SignOutView` are UserControls hosted by `SettingsWindow` / `AboutWindow` /
`SignOutWindow` on Windows and by pages (`PhoneUi`, `Views/PhoneShell.cs`) on a phone; a `phone` flag hides what a phone
does not have. `AppController` drives either: windows and the tray, or `PhoneUi` (set by the single-view lifetime).

## Platforms

| | Windows | Android (stage 3) |
|---|---|---|
| UI | windows + tray | one Activity: pages under a page bar (`PhoneShell`: stack, system "Back", edge to edge, insets of the system bars and the keyboard), modal cards; portrait only |
| Secrets (session, keys.dat) | DPAPI, CurrentUser | AES-256-GCM, key in the Android Keystore (`KeystoreProtector`, alias `laterna-secrets-v1`, not exportable); a file from another device or install cannot be opened (CryptographicException) → a new sign-in; the key store failing now (IOException, e.g. right after a boot) keeps the session; test APKs check the protector at start ("Keystore self-check ok" in logcat, the emulator smoke test needs it). One key for both files: keys.dat carries a marker inside the encryption, so neither is taken for the other |
| Wallpaper | desktop only, position (`Fit`) | home / lock / both screens ("Where to set", `settings.json` `target`), one image; rc.12: "How to fit" (`fit`: `Fill` — the middle at the display's proportions, `Fit` — all of it over a blurred copy, `Stretch`; Windows' `Tile` / `Center` / `Span` = `Fill`); a new target or way sets the current image again (no step) |
| "Is the wallpaper on screen ours" (`CurrentPath`) | the registry's wallpaper path | the system's wallpaper id per screen (`WallpaperManager.getWallpaperId`): `WallpaperIdTracker` keeps the ids of the screens Laterna set with the path (`wallpaper-ids.json`); another id → `WallpaperIdTracker.External` (14g: "Hide" off, the rotation goes on); no id → "cannot tell"; with "both" on Android 14+ the lock screen mirrors the home screen (no id): it getting an id of its own means another app set it. A set the system refuses silently (device policy: `SetStream` returns 0) is an error, not remembered; the image does not go to the system's wallpaper backup |
| Interval | 1 min – 24 h, exact (a one-shot timer) | 15 min – 24 h (`TwpSettings.PlatformMinInterval`); while the phone sleeps the change may come later (background work: I3) |
| Defaults of a new installation | Landscape | Portrait (`TwpSettings.PlatformOrientation`), target both screens |
| Start with the system | Run key | none (`NoAutoStart`; the background work of I3 needs none) |
| Open folder, wallpaper position, tray | yes | no |
| Self-update | yes (stage 2) | no (stage 3 I5: a banner with a link to Releases) |
| Device name in Telegram → Devices | "Laterna on Windows" | "Laterna on Android" (`T.DeviceKey` = `app.deviceAndroid`) |
| Sign-in | QR code (`LoginWithQrAsync`) | phone number → code → cloud password (`IPhoneLogin` in `Twp.Telegram/PhoneLogin.cs`: raw auth.sendCode / resendCode / signIn / checkPassword, the authorization handed to the library with `LoginAlreadyDone`; `CodeSettings` without flash call, missed call, app hash or Firebase). The UI is `PhoneLoginFlow` (states, no UI; tests over a scripted Telegram) and `PhoneLoginView` (15a–15r). The calling code comes from the SIM (`AppHost.CountryIso`), `PhoneNumbers` cleans and groups the field. The number, code and password are never logged or stored (the library's session has no number); with a number or a code on screen FLAG_SECURE is on (no "Recents" screenshot); the fields ask the keyboard not to learn. Test APKs: a `tg://login` probe button (I2.1) and "Login self-check" in logcat (the emulator smoke test reads it) |

## Build and test

Requires .NET SDK 10 (see `global.json`).

```sh
dotnet build Laterna.slnx                 # Windows head builds on Linux too (EnableWindowsTargeting)
dotnet test --project tests/Twp.Core.Tests
dotnet test --project tests/Twp.Telegram.Tests
dotnet test --project tests/Twp.App.Tests       # headless windows, texts
dotnet test --project tests/Twp.App.UiTests     # renders + layout checks (see "UI checks")
dotnet test --project tests/Twp.Desktop.Tests   # Windows only
dotnet publish src/Twp.Desktop -c Release -r win-x64 -o publish   # single Laterna.exe
```

## Telegram API keys

Keys are never committed. The official release job reads them from **environment secrets** of the
`release` environment (`TWP_API_ID`, `TWP_API_HASH`), not repository secrets. Repository settings:

- Environments → `release`: deployment rule "Selected tags" `v*`, required reviewer = owner;
- the release job runs only for tags pushed to the owner's repository (`mrkaktuz` in `ci.yml`).

While the repository is private on the free plan, environments are only a label: the release job uses the
**repository secrets**, there is no reviewer gate (any `v*` tag pushed by the owner builds with the keys), and the
build provenance attestation is skipped (it needs a public repository). Before opening the repository: first create the
`release` environment with its secrets, tag rule `v*` and reviewer, then delete the repository secrets (in this order a
release fails safely with "Release secrets are missing").

Owner's test build: while the repository is private, every push to `main` also publishes the artifact
`Laterna-test-win-x64` with the Laterna keys built in, from the **repository secrets** `TWP_API_ID` / `TWP_API_HASH`
(Settings → Secrets and variables → Actions; environments need a public repository or a paid plan). Without those
secrets the step is skipped. Pull requests (forks included), tags and other branches never get it, and it stops
when the repository becomes public (anyone could download artifacts).

Before making the repository public:
1. delete the repository secrets `TWP_API_ID` / `TWP_API_HASH` (repository secrets are visible to every workflow, so a
   tag would otherwise build with them without the `release` reviewer, and so would a same-repository pull request
   that edits `ci.yml`); keep the keys only in the `release` environment;
2. delete the remaining `Laterna-test-win-x64` artifacts (Actions → run → Artifacts), or open the repository no earlier
   than 7 days after the last push to `main`. Version `0.0.1-test.<run>`; the log's start line
shows the full version, and a separate line `Telegram API keys: BuiltIn|Environment|Custom` (or `none`) names the level
in use, never the values.

To check a contribution locally, set the environment variables `TWP_API_ID` and `TWP_API_HASH`
(your own, from <https://my.telegram.org>) before starting `Laterna.exe`; without keys the app shows a
message and does nothing else.

"Your own API keys" (Advanced) is off in normal builds (owner's decision 25.11.2026): no fields, `keys.dat` is never read.
Build with `-p:TwpOwnKeys=true` (defines `TWP_OWN_KEYS`, sets `AppHost.OwnKeysEnabled`) to turn it on. CI passes
`-p:TwpOwnKeys=false` explicitly, so an environment variable `TwpOwnKeys` (MSBuild reads those too) cannot turn it on.

Which keys are used (`ApiKeyResolver`): 1) the user's own keys from Advanced (`keys.dat`, encrypted; only with
`TwpOwnKeys`), 2) the `TWP_API_ID` / `TWP_API_HASH` environment variables, 3) the keys built into the official build. Invalid keys at a
level are skipped. A session belongs to the keys it was created with (the library encrypts it with `api_hash`), so
changing own keys ends the session and asks for a new sign-in.

## Built-in keys: masking

The keys are never committed and never in `AssemblyMetadata`. `src/Shared/TwpKeys.targets` (imported by both heads) runs on every build:
without `TWP_API_ID` / `TWP_API_HASH` it writes a stub (no keys; switching from a keyed build in the same obj folder
recompiles without them). With them (CI) an inline MSBuild task checks the format (a wrong value fails the build
without printing it), XORs `id:hash` with a random pad made for this build, stores the result reversed in
`obj/…/TwpBuiltInKeys.g.cs`, and `src/Shared/BuiltInKeys.cs` (linked into each head) reverses that at run time. Neither value appears as text
(ASCII or UTF-16) in `Laterna.dll` / `Laterna.exe`; `tools/check-keys.ps1` checks that in CI together with
`Laterna.exe --has-builtin-keys` (exit 0 = keys built in and valid, 3 = none; prints nothing). This is masking, not
protection: a determined person can still recover the keys from the program (accepted: they identify the app, not a user).

## Third-party notices

`THIRD-PARTY-NOTICES.txt` (repository root; one file for both heads: in Laterna.exe and, as `assets/THIRD-PARTY-NOTICES.txt`, in the APK) is generated by
`python3 -I tools/notices.py --runtime <version> --android-runtime <version>` from
`src/Twp.Desktop/packages.lock.json`, `src/Twp.Android/packages.lock.json`, the NuGet cache and the workload packs
(`--packs-dir`, default `$DOTNET_ROOT/packs`; the runtime inside the APK: .NET for Android `Microsoft.Android.Runtime.36.android`
and its Mono host, version = the workload's, e.g. 36.1.118, and `Microsoft.NETCore.App.Runtime.Mono.android-arm64` of
`--runtime`); a license text shared by several packages (the AndroidX bindings) is given in full once: for every package its version, URL, copyright and full license
text (its own license file, or the standard MIT text with the package copyright) plus the THIRD-PARTY-NOTICES the
package ships (native Skia, HarfBuzz, ANGLE…); the Lucide icon and Inter font licenses (`tools/notices/`); the
.NET runtime license and notices of the bundled runtime version (`dotnet msbuild src/Twp.Desktop
-getProperty:BundledNETCoreAppPackageVersion`). It fails on a copyleft license (SPDX expression, or GPL/LGPL/MPL/EUPL… spelled out in the
package's license text), on a package without an SPDX expression that is not in `REVIEWED_FILE_LICENSES` (a new one
is reviewed by hand and added there), and on a package missing from the cache. Avalonia.* and Tmds.DBus.Protocol use
the license texts of their repositories (`tools/notices/`), which carry the copyright line the license asks to keep. The file is built into Laterna.exe (About → Third-party libraries) and also put next to the
exe in artifacts and the release zip; the app prefers the file next to the exe. The Android job of CI (ubuntu: both
package trees, the win-x64 runtime pack fetched by restoring a throwaway self-contained console project for win-x64,
the workload packs) runs the tool with `--check` and
fails when the committed file is stale; the Windows jobs check that it names the runtime they bundle (a release fails
otherwise) and the Android job that the APK carries the same file. A test (`NoticesTests`) fails when a package of either
lock file is not listed. Notices are not the package's license: the .NET for Android notices name GNU binutils (build
tools of the SDK, not in the APK) — reviewed for stage 3; a section of the runtimes' notices with a copyleft license
text fails the tool unless it is in `KNOWN_COPYLEFT_SECTIONS` (reviewed by hand), and the header says these notices
also cover SDK build tools. The Apache-2.0 NOTICE files of Kotlin, kotlinx.coroutines and kotlinx.serialization
(`tools/notices/*-NOTICE.txt`, from their repositories; the bindings' notices carry only the license) are added as
blocks of their own. The x64 runtime packs (test APK) must carry the same texts as arm64. The APK also carries Laterna's
`LICENSE` (`assets/LICENSE.txt`; LICENSE §3, §13), CI compares both assets with the repository files. After changing packages: restore both heads and publish once for win-x64 (the runtime pack), run the tool, commit.

## UI checks

`tests/Twp.App.UiTests` renders every window state of docs/design/HANDOFF.md (sign-in 1a–3c incl. 2d, "What to show" 4a–4e
incl. the bottom of the window, "Advanced" opened, own-keys fields, sign-out 4f–4h, About 8a–8b) with headless Avalonia + Skia and the bundled Inter font — the same drawing as on Windows —
in uk/en × light/dark × default and minimum size, and checks the layout programmatically (`LayoutChecks`): cut or
wrapped control labels, text taller than its box, anything outside the window, overlapping controls, icon-only
buttons and button texts off centre, controls sticking out of a clipping card (ClipToBounds; the search stops at a scroll viewport), text cut by MaxLines, radio circles off their label, switches off their row, numbers off centre,
uneven interval segments, the text of a drop-down list (closed and every item of an open one) off centre, number boxes
without the 8 px corners (their focus/error ring 10 px, 2 px, not cut by a clipping parent; the spinner button at the
right edge rounded 7 px on the right — the two spinner buttons sit side by side) (tolerance 1 px). Renders include an
open list (9v), a focused number box (9w-focus), "Updating…" (9u, 9u-first) and the 8 tray sync frames on a light and
a dark taskbar (6h-strip-light/dark). `TrapTests` hold deliberately broken markup for every check, so a check
that stops catching its class of mistakes turns red. A text that may be cut on purpose carries the class `may-trim`,
a control label that may take two lines `may-wrap`.

```sh
TWP_UI_RENDERS=/tmp/ui-renders dotnet test --project tests/Twp.App.UiTests   # PNGs: <lang>-<theme>-<size>-<id>.png
```

Phone pages (stage 3, `PhoneTests`): home 14a–14i, "What to show" 16a–16j, "Set up" pages, the keyboard (18c), the
sign-out card, About and its notices, the sign-in page of I1 — at 360×800 and 412×915 dp, uk/en × light/dark, with a
status bar of 32 and a gesture bar of 24 — pass the same checks plus `UnderSystemBars` (nothing a finger presses lies
under a system bar or the keyboard); `PhoneBehaviourTests` cover the phone's defaults, the 15-minute minimum, the hidden
Windows rows, "Back" (Cancel; with changes it asks; settings.json unchanged in both branches) and the notices. PNGs:
`phone-<lang>-<theme>-<width>-<id>.png`. Segments use `EvenGrid` (a UniformGrid whose columns add up to the width:
5 × 76 = 380 in 378 lost the last segment's edge).

CI (ubuntu) runs it and uploads the PNGs as the artifact `ui-renders`. Adding a state: add a step with its HANDOFF id
in `StateTests` (it is then rendered and checked in every variant). Not covered: the system window frame, the tray
menu (Win32) and the Cascadia/Consolas font of 8b — those stay in the manual final run. In headless tests the image platform
is reachable only from the session's thread: the app decodes previews on a worker thread (`NextPreview.MakeAsync`),
tests use `NextPreview.Decode` / `NextPreview.Maker` on the session's thread (collection `Preview`, not parallel).

## CI

`.github/workflows/ci.yml`:
- Core and Telegram-mapping tests on ubuntu-24.04, windows-2022, windows-2025; also on macos-15 (public repository only), which a release does not wait for: no macOS head is shipped and a hosted macOS runner may not be given (capacity). It becomes required with an iOS head;
- Windows head: platform tests, publish, smoke start on windows-2022 and windows-2025;
- Android head (every push, ubuntu-24.04): `tools/check_apk.py selftest`, test APK (`yydev.laterna.test`, versionName
  `X.Y.Z-test.N`) with the badging, 16 KB alignment and marker-keys checks (see "Android build"); a keyed test APK on
  `main` of the private repository (test key if set, else the runner's debug key);
- Android emulator (tag or manual run of the workflow): smoke start of the test APK on API 33–36
  (`tools/android-smoke.sh`, screenshot and logcat as artifacts; stage 5: a phone stays in portrait when the system
  turns). Android tablet (same triggers, profile `pixel_tablet`, API 34, 35, 36; `tools/android-tablet.sh`): the facts for
  the tablet plan — the app in both positions (it must turn, and a turn must not make the activity again), a cold start
  in landscape with the system's events, the tablet probe (the display's shorter side, the window, the launcher's
  DesiredMinimum, the orientation the system took from the manifest; a probe picture set once with "Fill"), the home
  screen in both positions, `dumpsys wallpaper`; artifacts `android-tablet-N` (3 days). The release does not wait for it: the draft is
  published by hand after it is green;
- tag `vX.Y.Z[-pre]` → release build with keys (environment `release`; keys checked by `tools/check-keys.ps1`) →
  draft GitHub Release with the zip (Laterna.exe + THIRD-PARTY-NOTICES.txt + LICENSE.txt), its SHA-256 and a build provenance attestation;
  plus `Laterna-<version>-android.apk` (arm64-v8a, signed by the separate step) only when the release key is set — until
  the opening it is not, and the release is Windows only;
- push to `main` of the private owner's repository → also the test build `Laterna-test-win-x64` with keys (repository
  secrets, see "Telegram API keys"). Other branches, tags (test step) and pull requests never get keys.
- Restores are locked (`packages.lock.json`, CI=true → locked mode). All projects share one RID set
  (`RuntimeIdentifiers` in `Directory.Build.props`), so the same lock files serve `dotnet test` and
  `dotnet publish -r win-x64`. After changing a package version or the RID set run `dotnet restore`
  and commit the updated lock files.

GitHub has no Windows 10/11 client runners — manual checks are in [TESTING.md](TESTING.md).

## Local data (Windows)

`%LocalAppData%\Laterna\`:

| File | What | Protection |
|---|---|---|
| `session.dat` | Telegram session (only after a finished sign-in) | DPAPI (CurrentUser) |
| `session.pending.dat` | session of a QR sign-in in progress; renamed to `session.dat` when the sign-in succeeds, deleted at start and on sign-out (an unfinished sign-in is never taken for a session) | DPAPI (CurrentUser) |
| `settings.json` | settings: channels — `channels` (list, 1–10, order kept) plus `channel` = the first of them, so 0.1.x still reads the file; a new installation (no file yet) is written by the Windows head with `TwpSettings.DefaultChannels` (five public channels) before the engine starts; a file without `channels` (0.1.0) is a one-channel list; a file with neither `channel` nor `channels` gets the channels of a new installation (stage 4); bad names, non-string items and duplicates are dropped on load, more than 10 cut to 10, nothing left or not a list → `channel` alone (the rest of the file is kept); saving in 0.1.x writes the file without `channels`, so after going back to 0.1.x and saving there only the first channel remains; mode (`Latest` / `Posts` / `Keywords`), N (10–1000, default 10; 100 before stage 4), words, `latestOrientation` / `keywordOrientation` (`Landscape` / `Portrait` / `All`; missing or unreadable → `TwpSettings.PlatformOrientation`, Landscape on Windows; an unreadable one is named in the WARN; `desktopOnly` of 0.1.0 – rc.2 is ignored and no longer written, no migration), stage 4: `sources` — channel name → its own source fields (each optional; anything unreadable is dropped, so a damaged entry falls back to the common values; rc.12: `off` — only `true` is written, anything else reads as on; rc.11 ignores it, so after going back the channel is on), interval (whole minutes 1–1440; the UI offers 30/60/180/1440 and "Custom…"), cache limit (1–50 GB), language, wallpaper position `fit` (`Fill` / `Fit` / `Stretch` / `Tile` / `Center` / `Span`; missing → `Fill`; Windows `WallpaperStyle` 10/6/2/0+Tile/0/22). Unreadable file → defaults + WARN | plain JSON, no secrets |
| `keys.dat` | user's own `api_id` / `api_hash` (optional; absent = built-in keys; read only in builds with `TwpOwnKeys`) | DPAPI (CurrentUser) |
| `hidden.json` | "Don't show this": image keys `channel/documentId` (a re-post of the same file stays hidden) | plain JSON |
| `index.json` | images found per channel + scanned range of message ids (incremental sync) + the channel's title (stage 2, shown in the settings; control and format characters removed, ≤ 128 characters); rebuilt if lost | plain JSON |
| `selection.json` | stage 2: images ticked in the gallery (≤ 1000), each with what is needed to download it again (channel, message and document id, caption, file name, MIME type, size) — independent of `index.json`; saved on every tick; entries with a bad channel, message id or MIME type are dropped on load | plain JSON |
| `avatars\` | stage 2 (I8 Ф5): channels' small profile photos `channel_0_<photo id>.jpg` (≤ 256 KB each, one per channel; a new photo id = one new download, the old file removed; files of channels no longer in the list removed when the gallery opens); the same file rules as `cache\` (own top-level names only, no links; a linked folder is not used) | — |
| `thumbs\` | stage 2: gallery thumbnails `channel_message_document.jpg` (Telegram's own ≈ 320 px JPEG, ≤ 1 MB each), ≤ 200 MB, oldest first; the same file rules as `cache\` | — |
| `state.json` | wallpaper on screen, time of the last change and of the last sync | plain JSON |
| `cache\` | images, ≤ 100 MB per file, extension from MIME type only | — |
| `update\` | stage 2: `update.json` (time and result of the last answered check, install attempts, a version that failed to install), a downloaded `Laterna-<version>.exe` with its `Laterna-<version>.LICENSE.txt` / `.THIRD-PARTY-NOTICES.txt` and `ready.json` (version and SHA-256 of each at unpack time), `swapped.txt` (the `Laterna.old.exe` an update left, until it is removed); see "Self-update" | — |
| `logs\laterna.log` | log without phone numbers, passwords or password hints, keys, QR tokens or user profile path | — |

## Local data (Android)

The app's internal storage, `<files dir>/Laterna/` (`Context.FilesDir`; other apps cannot read it, no storage permission):
the same files as on Windows (`session.dat`, `settings.json`, `index.json`, `cache/`, `thumbs/`, `logs/laterna.log`…), the
secrets encrypted with the Keystore key instead of DPAPI, plus `wallpaper-ids.json` (the system's wallpaper ids of the
screens Laterna set last and the path; plain JSON, no secrets) and rc.13's `cache/derived/` — files made from the
originals: `<original>.small.jpg` (480 px, the player's pictures; `SmallCopies`) and
`<original>.ready-<fill|fit|stretch>-<w>x<h>.jpg` (the wallpaper ready for the screen; at most three kept). They count
in the cache's size and limit, go with their original on eviction (`ImageCache.Evict`), orphans and `*.tmp` are removed
at start (`ImageCache.CleanOrphanDerived`); names are checked (`ImageCache.DerivedFor`: own original, a plain tag).
Backups take nothing: `allowBackup="false"` and
`data_extraction_rules.xml` exclude every domain (also the device-protected ones) from cloud backup and device transfer,
so neither the session nor the settings go to another phone (the session is bound to this phone's Keystore anyway).
Uninstalling removes the folder; the session in Telegram stays until it is ended there (README: sign out first).

Rules for these files (both platforms):
- writes are atomic (unique temp file + rename, retried briefly), one lock per file;
- a damaged or oversized file (`settings.json` > 64 KB, `hidden.json` > 4 MB) is kept as `*.corrupt` and
  defaults are used (WARN in the log). Readable JSON with invalid values (null strings, unknown enum numbers,
  out-of-range numbers, bad channel, unknown or null enum names — `TolerantEnumConverter`) is repaired field by field,
  and fields missing from the file take their defaults (`WithDefaultsForMissing`; a new settings field must be added
  there, a test checks it); a value of the wrong JSON type makes the whole file unreadable (set aside). A UTF-8 BOM is accepted; temp files left by a crash
  are removed at start; reads and renames are retried briefly (antivirus/indexer locks);
- `keys.dat` starts with a marker inside the encryption, so another protected file put in its place is ignored;
- JSON is source-generated (no reflection), ready for trimmed Android/iOS builds;
- the stores are owned by the engine: one instance per file in the app.

Selection: each of "Latest" and "By word" has its own orientation (`ImageClassifier.Fits`: Landscape = `Desktop`,
Portrait = `Phone`, an `Unknown` image only in All — the gallery filter of I8г must use the same rule); "Selected images" has
none (ticked on purpose). The window keeps N, words and both orientations as a draft (the "Set up" dialog card) until
Save; switching the mode keeps them.
Words: case-insensitive, `#` optional; captions and words are split into tokens the same way (`#sci_fi` =
`sci-fi` = `sci fi`); the last token may be the start of a word ("кіт" finds "кітик"); ≤ 20 words.
Rotation: random order without repeats until every image was shown once; a new round never starts with the image on screen.
"Nothing found" (empty selection) keeps the previous rotation.

## Engine (Core/Engine/WallpaperEngine)

- **Player: pause and history (stage 4, I2)**: `Pause()` writes `paused` (`AppPaths.PausedFile`), `Play()` deletes it and
  sets the last change to now (the next automatic change a whole interval after Play, none at once). While the file
  exists (`IsPaused`, read live, so the pages and a job's process agree) `ChangeAsync(onlyIfDue: true)` — the timer, the
  background rotation job — sets nothing; the sync goes on; "Next", "Back" and "Don't show this" still work and keep the
  pause. The history (`state.json` `history`, oldest first, at most `HistoryLimit` = 20, and `historyCursor`) is one list
  with a cursor (a position, not a key: with a small rotation a picture is in it more than once), as in a player: "Back" (`PreviousAsync`) goes to the usable picture before the cursor; "Next" and the
  schedule go forward through the history first and only at its end take a new picture from the rotation (appended,
  the oldest dropped past 20). Usable = downloaded, not hidden, of a channel still in the list; others are jumped over.
  `PeekNext` / `PeekPrevious` are exactly what "Next" / "Back" set (the side thumbnails). "Don't show this" takes the
  picture out of the history and sets the right one. An older `state.json` (no history) starts it with the picture on
  screen. `NextChangeShownAt` ("Next at HH:MM") = last change + interval, null while paused, before the first choice
  (I7), with fewer than 2 pictures or none on screen; `NextChangeAt` (the head's timer) is unchanged.
  `CountsByChannel()` — the rotation's pictures per channel (their sum = `Status.ImageCount`).
- **Phone UI of stage 4**: `PlayerHomeView` (player, banners, channel rows), `ChannelPageView` (a channel's source and
  `GalleryView(onlyChannel)`; variant B marks from `WallpaperEngine.WouldTake(channel, draft)` — the rotation's own
  selection over the channel's index, off the UI thread, words debounced 300 ms), albums in `GalleryView.Albums.cs`
  (by `ChannelImage.GroupId`; a last album that may continue on the next page waits for it), the tours `PhoneUi.Tour.cs`
  (markers written at the first show: `tour-home-2.shown` — rc.10's 4 steps, a new name so that rc.9's `tour.shown`
  does not hide it — and `tour-channel.shown` for a channel page's own tour).
- **rc.10, no "Save" on the phone**: the general settings (`SettingsView.AutoApply.cs`) and a channel's page apply a tap
  at once (after the radio group settles) and a field 1 s after its last change or when it loses the focus
  (`ApplyDelay`; a `Task.Delay` with a generation, not a `DispatcherTimer` — the headless tests have no timers). A value
  that does not pass shows its error at the field and the last good one stays; "Back" applies a pending field and goes.
  The home page: the hero and the "Channels" header stay, only the list scrolls; the scene's size comes from the height
  (`Layout`: `cw = clamp((H − fixed − 100) × 9/16, 112, 184|216)`); a swipe over the stage (horizontal after 8 dp and
  1.5 × |dy|, threshold 0.35 of the centre distance or a 500 dp/s fling) runs Back / Next at the release; "Setting…" on
  the current picture when a change takes over 150 ms (kept 400 ms); a side picture decoding over 150 ms is "Preparing…"
  and cannot be gone to. The log gets every change's duration and the system insets when they change (numbers only);
  hidden "Diagnostics" (five taps on the settings' title) saves `AppLog.Snapshot()` through the system's save dialog.
- **Channels only, no groups (stage 4)**: `WTelegramSource.GetChannelAsync` accepts a resolved `Channel` only when it is
  a broadcast channel (`TlMapping.IsBroadcast`: the `broadcast` flag set and no `megagroup`/`gigagroup` flag); a public group (a `Channel` in TL too)
  counts as "not found", so its chat and members' photos are never read.
- **Sources per channel (stage 4, I1)**: `TwpSettings.Sources` (`settings.json` `sources`: channel name → its own `mode`,
  `latestCount`, `latestOrientation`, `keywords`, `keywordOrientation`, each optional) over the common values (`mode`,
  `latestCount`… as before). `TwpSettings.RuleOf(channel)` is a channel's resolved source; `ValidSettings.RuleOf` adds
  its parsed words. The rotation (`ImageSelector.Select`) is the union of what every channel takes: channels of one mode
  are selected together as before (newest N per channel with its own N and orientation; the ticked images of the
  "Selected" channels; "By word" matches with each channel's own words, up to 1000 per channel, the channels in turns), so one
  source for all gives exactly the earlier result. `SettingsValidator` checks a channel's own values for that channel
  (`SettingsProblem.Channel`; rc.10: its own "Selected" with no tick and "By word" with no words are allowed — that
  channel gives nothing; the common values keep their rules, so Windows still asks for a tick), keeps sources only for channels in the
  list under their names there and drops empty ones. A change of any channel's resolved source is a source change
  (`TwpSettings.SameSource`: sync, rebuild). Windows edits one source for all: its page shows the first channel's
  (`WithCommonFromFirst`) and "Save" writes the common values with no `sources`. A file without `sources` (rc.8 and
  earlier) reads as one source for all from its common values; the default N is 10 (was 100).
  rc.12: `off` (the phone's "Take from this channel"): `ChannelRule.Off`; `ImageSelector` leaves the channel out, the
  sync goes over the channels on only (a problem of an off channel is not shown; nothing to sync is not a failure), its
  other values stay. With nothing to take and some channel giving nothing by its settings, its pictures also leave
  `_available` (not reachable by "Back"; the one on screen stays).

- **Sync** at start, then every `TwpSettings.SyncHours` (1/3/6/12 h, default 3; was 6), on "Update now", after settings change and when the network comes back.
  First sight of a channel: newest 400 messages; later only newer messages (page by page down to the last known
  id; a gap bigger than one sync is continued by the next syncs, the "newest scanned" mark moves only when it is
  closed), then older ones while the mode needs more (newest N not reached; "By word": up to 5000 messages back);
  ≤ 2000 messages per channel per sync. Ticked images are known from the gallery (`selection.json`), not fetched by id.
- **Gallery tabs** (I8 Ф5): the title is the cleaned `ChannelRef.Title` (`ChannelTitle.Clean`), else "@name"; a
  channel the sync found gone or protected shows its mark before its tab is opened. The photo version
  (`ChannelRef.PhotoId`) comes from the lookups the sync and a tab's first page make anyway (kept in `index.json` as
  `photoId`): the avatar asks Telegram nothing to find it out. `GetAvatarAsync` returns the file of that version from
  `avatars\`, else downloads `channel.photo` small (`DownloadProfilePhotoAsync`) once (one download per version even
  when two callers ask; the thumbnails' 2-at-once gate); unknown version, no photo or a protected channel — no
  request; FLOOD_WAIT pauses the gallery and the sync as for pages; a file that does not decode is the letter + WARN.
- **Mass actions** (I8 Ф6): `SetPickedMany` = one write of `selection.json` (`PickedImages.Change`) and one rotation
  update; the gallery passes the loaded, filtered, not hidden images of the tab; new ticks newest first up to 1000.
- **Gallery filter** (I8 Ф7): `GalleryFilter` — orientation by `ImageClassifier.Fits` (the rotation's rule) and size
  "at least" by the long and the short side (exact sizes only); view only, shared by the tabs until the app quits.
  Nothing loaded matches → up to 3 pages on their own per change, then "Search further".
- **Gallery** (stage 2, `WallpaperEngine.Gallery.cs`): pages of a channel newest first — up to 3 requests of 100
  messages per page, stopping once it has 30 images; thumbnails (the document's largest real `PhotoSize`,
  not the stripped one) at most 2 at once, from `thumbs\` when there; the original for the zoomed view from `cache\`
  or downloaded once into it (cancelled with the view, the part file removed; then the cache limit is applied, files
  no longer wanted first). A FLOOD_WAIT seen by the gallery pauses the sync too, and a running one pauses the
  gallery; offline or signed out the gallery shows only what is stored. A protected channel gives no page and no file
  request. Ticks: "Selected" = the ticked images only (no albums; post links were removed in 0.2.0); a tick is
  downloaded by a sync right away; ticking a hidden image removes it from `hidden.json`, "Don't show this" removes the
  tick. "Selected" cannot be saved with nothing ticked; after the last untick the previous rotation stays ("nothing
  found"). The window virtualizes rows;
  a thumbnail is decoded when its row is shown and released when it leaves (the test bounds it at 10 rows).
- **Several channels** (stage 2): synced one after another in list order, each with its own index. A channel that is
  not found, restricts saving or fails with an unexpected error (ERROR in the log with its name) gets its own backoff
  (the error-backoff steps) and is skipped until then, without stopping the others; "Update now" and a settings
  change retry it at once. Network errors, FLOOD_WAIT and sign-out stop the whole sync (one account). The stage-1
  status (not found / restricted) shows only when every channel has that same problem; otherwise the status has
  `ChannelProblems` (tray with several channels: "Some channels are unavailable (n)"). "By word" takes its 1000
  matches in turns across channels (message ids are per channel). A FLOOD_WAIT during a channel check ("Add",
  Save) pauses the sync and further checks too. "Latest" = the newest N of each channel; the cache limit is
  filled in turns across channels (newest of each first), so one big channel cannot take the whole cache. A channel
  removed from the list leaves the rotation at once; its files stay until eviction needs the space.
- **Downloads**: newest wanted first, one at a time; the first file becomes the wallpaper at once.
- **Cache limit**: only the newest wanted images that fit into the limit together are downloaded and kept (the
  rest of a bigger selection is not fetched, so nothing is re-downloaded on every sync); files no longer wanted
  are evicted first (oldest first); the wallpaper on screen is never deleted; only own top-level files
  (`channel_message_document.ext`), never links or anything outside `cache\`. Lowering the limit evicts at once.
  Downloads go to a fresh `name.<random>.part` (CreateNew) and are moved into place; a link at the final name is
  replaced, never written through. If the cache folder or its parent is a link/junction, nothing is downloaded or deleted.
- **Index** (`index.json`) is not trusted: null/foreign/duplicate entries and non-image MIME types are dropped on load.
  Telegram errors reach the engine only as Core types (`TelegramConnectionException`, `NotAuthorizedException`,
  `FloodWaitException`, `ChannelNotFoundException` incl. CHANNEL_PRIVATE, `TelegramRequestException` for the rest).
- **Schedule**: the controller ticks every 15 s; when the next change is due before the next tick
  (`Engine.NextChangeAt`), a one-shot timer wakes it exactly then (otherwise a 1-minute interval took ~75 s). The
  interval counts from the last change and survives restarts; after sleep or a long shutdown
  exactly one change happens, then the count starts again. Times in the future (clock moved back) count as overdue.
  Changing channel/mode shows the first image of the new selection as soon as it is downloaded.
- **Status** priority: login > offline > flood > sync > empty > ok. Offline (OS event) = no Telegram calls; online =
  reconnect + sync (a flapping network starts at most one sync per 30 s; going offline cancels a running sync).
  FLOOD_WAIT pauses sync until it ends (network events do not shorten it). Failed syncs retry with growing delays:
  network 1/2/5/15 min, unexpected errors 1/5/30/360 min. Changing the source during a sync cancels and restarts it.
  A wallpaper that cannot be set is retried after 5 min (one WARN). Expected failures
  (network, timeouts, FLOOD_WAIT, revoked session, protected/unknown channel) are WARN; unexpected ones ERROR.
- A revoked session stops sync (state login); the cache keeps rotating. Signing in (again) starts a sync at once.
  Between syncs a cheap "who am I" request every 10 min (online only) notices a session ended from the phone.
- An unknown/private or content-protected channel is not retried on every tick: it follows the error backoff
  (the Telegram source also remembers "not found" for 10 min); changing the settings or "Update now" retries at once.
- The index stores the channel id; if the username now points to another channel, its index is reset.
  A sync cancelled by a short offline is finished when the network is back.
- **Deep index** (0.3.1, `WallpaperEngine.Deep.cs`): after a completed sync (new posts first) a separate run reads the
  channels' older history in pages of 100 (`getHistory` only, no files), channels in turn, until a channel's index holds
  1000 pictures, its start, or 3000 posts (`DeepIndexImages`/`DeepIndexPosts`). At most one deep request per 1.5 s for
  the account (`DeepPace`, ≤ 40/min). FLOOD_WAIT pauses the account (sync + gallery) and the sync after the wait starts
  the deep run again — also one seen by the gallery (`NoteFlood` cancels it; the pacing checks the wait before every
  request). A channel failing in the run is skipped for that run (the others go on); a network error or timeout (the
  library may be waiting out a short FLOOD itself) waits 5 min before the tick tries again, an unknown error 30 min. A
  sync, going offline, sign-out, the system job's stop (`CancelSync`) or shutdown stop it. The index
  is its bookmark (`OldestScannedId`), written every 5 pages and at the end: it goes on from there after a restart (the
  tick starts it when no sync is due, by the network rule of the automatic sync). `IndexingImages` /
  `DeepRunning` give «Індексую… знайдено N» / «Індекс у черзі» (channel row and page). The gallery serves what the index
  holds (one request for posts newer than the index on the first page), then older pages from the network; a line
  marks the boundary (`GalleryView.IndexEnd`, `Engine.IndexedOldest`). Word hints come from the whole index (several
  channels: counts added up). `index.json` is written compact (no indentation, letters unescaped). A channel removed
  from the list loses its index after the next sync; the gallery or a look at a channel not in the list creates no entry.
- **Master copies** (0.3.1, `WallpaperEngine.Masters.cs`, Android `Platform/AndroidMasterCopy.cs`): after a download
  (sync or the zoomed view) the original is replaced by a copy scaled down to cover the display (portrait; a tablet —
  a square of the longer side, both positions, `ScreenClass.MasterNeed`, stage 5 T2) in "Fill" —
  same format (JPEG 95 since 0.3.2, PNG with transparency, WebP 100), the EXIF turn applied; not bigger than needed, a BMP, a
  format that cannot be written the same way, or out of memory → the original stays. The copy is written as a
  `.part` and moved over the original (`ImageCache.CommitFile`), so an interruption leaves one or the other; leftovers
  go at start. One at a time in the background. `masters.json` (`AppPaths.MastersFile`) keeps per file: master or
  original, and the screen it was made for; a file is recorded as the original (and written) before its master is
  made, so a process killed while decoding leaves an original, and one killed after the move is told by the file's
  length (≠ the size Telegram gave). Masters are made for the largest screen seen so far. `ProcessOldCache` (when the
  tabs show; not while `AppHost.TourRunning`) does the older cache; masters made for a smaller screen are not removed —
  the downloads fetch the wanted ones' originals and write them over (a post gone keeps its master). A copy not smaller
  than the original is not kept. Android decodes with `ImageDecoder` straight to the copy's size, under the process's
  one big-decode gate (`AndroidWallpaperSetter.DecodeGate`); the format follows the content (a WebP lossless stays
  lossless, an animated one and a name not matching the content stay originals). "Save" (`Engine.SaveOriginalAsync`) gives the system the cache file when it is the original,
  else downloads the original into a temp `.part` that is removed afterwards. Colour labels and small copies are keyed
  by the file name and stay. The cache limit counts files as they are on disk (`Fitting`). Windows has no masters.

### Engine on Android (stage 3, I3)

- **Pause on a phone (stage 4)**: the background rotation job runs as usual but changes nothing while `paused` exists;
  the sync job is not affected. The test APK's seed self-check pauses, runs a due rotation and checks the wallpaper id
  did not change ("pause held"), then plays.
- **One engine per process** (`AppHost.Engine`): the pages (`AppController`) and the background jobs use the same
  object, so a sync or a change never runs twice. Avalonia builds the app (and the controller object) in every process,
  also in one the system started only for a job; the controller **starts** (session, sync, timers,
  `BackgroundWork.PagesStarted`) only when an activity is created (`AppHost.StartWithActivity` →
  `MainActivity.StartPagesWith`; logcat "Pages started"). A job's process runs no pages.
- **Start with a saved session** on a phone: `SetSource(source, syncNow: false)` — the first sync follows the automatic
  rules (due, not on mobile data) at the next tick; Windows syncs at once as before.
- **Network of the automatic sync (I7)**: `TwpSettings.SyncNetwork` (`WifiOnly`, the default and the reading of a missing
  or unknown value; `Any`). With `Any` `WallpaperEngine.AutoSyncAllowed` ignores `AutoSyncAllowedProbe` (so no 14k
  note) and the sync job is `NETWORK_TYPE_ANY` (`BackgroundWork.SyncNeedsUnmetered`); a change replaces only the sync
  job (the rotation's period is kept). "Update", the gallery and the sign-in sync use any network either way. Windows
  ignores the field.
- **The first wallpaper of a new installation (I7)**: before the settings are loaded, `FirstChoice.MarkIfNewInstall`
  writes `first-choice.pending` (`AppPaths.FirstChoiceFile`) when there is no `settings.json` yet (an update from rc.7
  has one, so it is not asked); the Android host has `AsksFirstWallpaper`, so its engine gets `FirstChoiceFile`. While
  the file exists (`AwaitingFirstChoice`) `ChangeAsync` sets nothing — the sync's "first", the schedule, the background
  job, "Next", "Hide" — and the sync still fills the cache (the rotation rebuilt for the first files and every 10).
  `FirstCandidate` is the picture of the question (15u): the rotation's next downloaded one, then kept while it is
  there, so the preview does not change under the person; `ChooseFirstAsync` sets exactly that one with the saved
  target (the page applies the chosen target first) and deletes the file only after a successful set (if it cannot,
  the process goes on as chosen and a new one asks again). A file, not a settings field: "Save" never rewrites it, and a
  job's process sees the same. Windows never sets the path.
- **FLOOD_WAIT and the error backoff are kept in `state.json`** (`FloodUntil`, `RetryAt`; dropped if more than 2 days
  ahead), so a new process — a phone's usual case — does not ask Telegram again before the pause ends.
- **Jobs** (`Twp.Android/Platform/BackgroundJobs.cs`, the system's JobScheduler — no WorkManager dependency): id 1
  rotation, periodic at the interval (≥ 15 min; flex `BackgroundWork.Early` = min(5 min, interval/3), which the builder
  raises to the system's minimum, max(5 min, 5 % of the interval)), no network constraint; id 2 sync, every 1–12 h (the settings, 3 by default),
  `NETWORK_TYPE_UNMETERED` ("Wi-Fi only") or `NETWORK_TYPE_ANY` ("Any network", I7); its period is the settings' check
  period (stage 4; a new period replaces the job). Both persisted (`RECEIVE_BOOT_COMPLETED`, a normal permission; no receiver of ours).
  Checked at every process start and on `WallpaperEngine.SettingsApplied`: the wanted `JobInfo` is built and compared
  with the planned one (interval, flex after the builder's limits, network, persisted, service); the same → left alone
  (scheduling it again would restart its period, and would stop it if the system had just started the process to run
  it), else the same id replaces it. Android defers them in Doze and runs a missed periodic job once (no backlog).
  "Force stop" cancels them until the app is opened. After "Sign out" they stay: the rotation goes on from the cache
  (as the timer on Windows), the sync finds no session and does nothing.
- **Rotation job** → `WallpaperEngine.RotateIfDueAsync(early)` with `early` = the planned job's flex (a run at the start
  of its window is not "not due" for a whole period): cache only, never a Telegram call (works signed out).
- **Sync job** → `BackgroundWork.SyncAsync`: once the pages have started in the process they own the session file and
  the job only uses their client (nothing without one). Before that the job opens the saved session itself — outside
  the owner lock (the Keystore can be slow) — sets it with `SetSource(source, syncNow: false)` (no "signed in, sync
  now", the backoff stays), runs `SyncIfDueAsync` and closes it, unless the pages started meanwhile and took it over
  (`BackgroundWork.TakeOver`, same keys only), so the session file never has two writers. **Stopped by the system**
  (Wi-Fi gone, time limit; `OnStopJob`): the sync is cancelled (`WallpaperEngine.CancelSync`, finished by the next one)
  unless an activity is in the foreground (the sync may be the person's), and the job is planned again.
- **Metered networks:** `AutoSyncAllowedProbe` (`!ConnectivityManager.IsActiveNetworkMetered`) holds back the
  automatic syncs of the open app too (tick, network back); "Update now" and a new sign-in sync anyway (P9).
  `WaitingForUnmetered` (held back and the last sync older than the check period) is the home page's "Waiting for Wi-Fi" note (HANDOFF 14k).
- **Setter** (`AndroidWallpaperSetter`): `BitmapFactory` with `inSampleSize` (`Downscale.SampleSize`: the largest power
  of two that still covers the screen after the system's centre crop, scale = max(screen w / w, screen h / h), screen =
  `WallpaperManager.DesiredMinimum*`), halved again on OutOfMemoryError (twice at most); sample 1 → `SetStream` (the
  system decodes in its own process) with a crop hint of the middle (`Downscale.CenterCrop`, rc.12: without it a wide
  picture started at its left edge); decoded ones (rc.11/12) are cut to the middle, scaled to just cover the display
  (`Downscale.CoverSize`) and handed over as a JPEG 95 by `SetStream` (a picture with transparency, or a refused JPEG:
  `SetBitmap`, the system's PNG). A phone's display is taken portrait (min, max of `DisplayMetrics`): a background change
  while another app is in landscape lays it out the same. A tablet's is the whole display as it is now
  (`Display.GetRealSize`, `ScreenClass.WallpaperFrame`, stage 5 T2): Android 14–16 keep one picture cut once by the
  hint and show a wider one from its left edge (the T2 grid probe, `tools/probe-grid.py` in the tablet CI job), so only
  the position it is set in is shown right; ready files are per position (their name carries the size). `Fit` decodes by `Downscale.FitSampleSize` (the picture inside the
  display) and draws a display-sized frame: a 1/32 copy of the middle stretched back (the blur), black 40 %, the
  picture fitted; `Stretch` scales to the display; OutOfMemoryError there → as `Fill`. `allowBackup: false`; id 0, a
  failed decode or any Java `Throwable` = IOException.
  rc.13 (a slower phone: 3768×8192 PNG — 7.6–9.2 s per change, the same original decoded up to four times): a heavy
  picture (PNG / WebP / BMP, over 2 MB, or not "Fill") is set from a ready JPEG in `cache/derived/` (made by
  `PrepareAsync` ahead, or by `SetAsync` itself; one task per ready file — a set waits for a prepare running for the
  same picture — and one big decode at a time); the open player asks `WallpaperEngine.PrepareAround` (the next, then
  the previous; nothing ahead for changes in the background). A light JPEG with "Fill" goes as before. The player
  decodes only small copies (`SmallCopies`: one decode per original, one at a time, a sweep over the mix while the
  player is open). Log: "Wallpaper prepared in N ms", "Wallpaper set from its ready file in N ms".
- **Test APK self-checks** (logcat, `tools/android-smoke.sh`): "Jobs self-check ok" at start (verifies only). Activity
  extras: `--es laterna.selftest jobs` — 15 min, then 1 h: exactly one rotation job with that period, then back ("Jobs
  replace self-check ok"); `keepalive` / `keepalive-off` turn «Працювати постійно» on and off (0.3.6: the foreground service,
  the planned alarm and its one-off job, the screen off and on); `seed` fills the cache from `TestSource` (generated noisy PNGs, no network) through the
  engine's own sync, times "Next" (best of three, ≤ 3 s) and leaves a marker so the next rotation job is due; the smoke test then
  kills the process and forces the rotation job, which logs "Rotation job: changed, wallpaper id A -> B" (and the
  job's process must not log "Pages started" or "Background work scheduled"); `wallpaper` puts a noisy 6000×3990 PNG
  on both / home / lock screens and checks the wallpaper ids and ≤ 10 s ("Wallpaper self-check ok (…, decoded at
  1/N, …)"). Doze and a reboot are not automated (manual: TESTING, the owner's mini-probe P7).

### Gallery on Android (stage 3, I4)

- **Stage 4**: a channel's page shows `GalleryView(onlyChannel)` — no tabs, the filter next to "Albums / Each", "⋮" only
  in "Selected". In "Newest" / "By word" `TakenMarks` replaces the ticks (variant B: taken = Accent frame and a check
  bottom right, the rest at 0.32; the view has no "Select"), counted by `WallpaperEngine.WouldTake` off the UI thread.
  Albums (`GalleryView.Albums.cs`): the pictures of one `GroupId` as one tile (a stack of its first three by message
  id, the count, one tick for all of it, "m/n" for part; hidden pictures are left out), opened by a tap (its page shows
  "Post N" and "Select the whole album"); a last album that may continue on the next page waits for it. Loading in
  motion (П11): one shared pulsing brush for the skeleton tiles, thumbnails slower than 50 ms fade and scale in
  (220 ms, 12 at a time, then waves of 40 ms), the original downloading for the mix shows a ring and its percent
  (`WallpaperEngine.DownloadingNow`); all of it follows the system's animation scale (`Motion.Scale`, 0 = none).

- `GalleryView` (UserControl) holds the gallery; `GalleryWindow` is a thin window around it on Windows (forwards the
  members the tests use; `Ui.Call` redirects to the view), `PhoneUi.ShowGallery` hosts it as a page
  (`GalleryView(app, phone: true)`, `GalleryView.Phone.cs`).
- Phone layout (HANDOFF 9, П. 5): the page bar gets `PhonePage.Actions` (filter button with an Accent dot, "⋮" as a
  `Flyout` built on each opening), the Windows filter panel is hidden and a 44 px "filters on" row (17d) shows over the
  grid; 3 columns (`PhoneColumns`), square tiles, gap 4 (`PhoneGap`); long press = `Holding` (touch) → `TileView.Hold`;
  the filters as a bottom sheet through the shell's modal layer (class `sheet`: to the bottom edge, its content padded
  above the navigation bar; a tap on the scrim, Back, a swipe down on the handle close it); the sheet's controls drive
  the same hidden Windows controls, so the state and "Reset" are shared. The view: no arrows, swipe ≥ 48 px, caption
  and a full-width 48 px Select at the bottom, `gal.hiddenPhone` with eye-off for a hidden image; the page bar is hidden
  and the shell turns dark (`PhonePage.Dark` → `InsetsManager.SystemBarColor`, light system icons).
- Resources in code that runs before the view is in the tree are bound (`GetResourceObservable`), not looked up.
- `Twp.App` gives its internals to the assembly named `Laterna` (the Android head's test-APK self-checks reach the pages).
  The Windows exe has the same assembly name, so it can see them too: accepted (review I4) — not a security boundary,
  and nothing in the Windows head uses them.
- Test APK: `--es laterna.selftest gallery` opens the page over `TestSource(1000)` (light: a shared small preview, no
  files ahead), scrolls to the end, checks ≤ 36 pictures held at once, the process PSS ≤ `GalleryPssLimitMb` (450 MB,
  the I4.3 bound) and Back (view → grid → page before): "Gallery self-check ok (…)".

### Screens and tabs on Android (0.3.0)

- `AppHost.UsesScreens` (Android) makes `MixStore` (`mixes.json`) and `Screens` (`screens.json`) with the engine. The
  engine then never changes the wallpaper itself: `Screens` sets the hook `WallpaperEngine.Wanted` (what to download
  and keep), and the home and lock screens change on their own (`ScreenPlan`: `None` = not set up yet, `Mixes`,
  `Single`, `LikeHome` (lock only), `Off`). 0.3.1: no built-in mixes (`Mix.Defaults()` is empty, 20 mixes in all); a
  0.3.0-dev mixes.json's built-in ones become own ones on load (`MixStore.Migrated`, names from `mig.*`).
- "Up next" = `Screens.Upcoming(screen, 3)`: forward in the history after "Back", then the queue on a copy of its state
  (nothing moves; a small mix goes round, so the picture on screen can come again).
- Colours (RC14 1.3а): a colour rule takes only posts whose colour is known. A label is decided (1) from the post's
  tiny "stripped" thumbnail that comes inside it with the sync — no request of its own (`StrippedThumb` puts Telegram's
  fixed JPEG header back — 623 bytes up to the scan's start; the end marker only after the scan data, `HistoryScan.Inline`, `WallpaperEngine.ClassifyInline` → `SmallCopies.ClassifyBytes`); only
  posts without a label get one this way; (2) from the small copy once it is made — it is the better picture and
  decides again. A colour rule scans further back (count × 8, `Screens.NeedsOlder`). After each sync the labels of posts
  no longer in the index go (`ColorStore.Keep`), so colors.json stays small.
- "Not from Laterna" per screen: `IWallpaperSetter.IsOurs(screen)` — on Android `WallpaperIdTracker` keeps each screen's
  id as Laterna last left it there (`OwnHomeId` / `OwnLockId`); another app's wallpaper changes it.
- UI: `PhoneShell` has the bottom bar (`NavTab` Channels / Wallpapers / Mixes, `ResetToTabs`, `SwitchTab`; each tab
  keeps its stack; a tap on the active tab → its root and `PhonePage.Reselected`; "Back" on the root of Channels or
  Mixes → Wallpapers, on the root of Wallpapers → the system). Pages with `PhonePage.NoNav` (the settings, About) and
  whole-screen ones (`NoBar`, `BarHidden`) hide it; while it is shown the page gets 0 as its bottom inset.
  `ScreensView` (the "Wallpapers" tab: banners, the "no mixes yet" card 32r2, `ScreenCard` × 2), `PhoneUi.Screens.cs`
  (the "Change" sheet 31g with the picker 31g2, the self-update banner's flow and the permission sheet 31i),
  `IntervalChooser`, `MiniPicture` (a small copy decoded at 2× its width; a post not downloaded yet shows Telegram's
  thumbnail, as the gallery does).
- **First load and tour** (0.3.1, `PhoneUi.Tour31.cs`, HANDOFF 16.1–16.2): a new install (I7's marker
  `first-choice.pending`) gets `tour-031.json` (`{"step":0}`); step 0 is the first load (32a: no bottom bar —
  `PhoneShell.NavSuppressed` —, no gear, the channels being read, «Спробувати знову» / «Вийти з Telegram» on an error)
  until one channel is read (`Engine.Scanned`), then the start dialog. Steps 1–6 are worked out every 300 ms from what
  is on screen and in the data (a sheet closed leads back), drawn in `PhoneShell`'s own top layer (`SetTour`): one
  target — a dimming with a hole and an Accent ring (taps elsewhere do nothing); a form (the rule, «Вибрати», «Змінити»,
  the add-channel sheet) — a pinned card over its action, no dimming, with the live checklist; the action is checked
  through hooks (`TourAddCheck`, `TourNewMix` / `TourNewMixCheck`, `TourRuleCheck`, `PickDone`, `TourChangeCheck`):
  nothing is saved while an item is wrong, the card names it. "Back" closes only a sheet (`PhoneShell.BackGuard`).
  The step is saved; a restart goes on from it. «Пропустити тур» asks (32b2) and says where to take it again (32b3).
  The old cache's masters wait for the tour (`AppHost.TourRunning`) and start at its end. Headless tests that do not
  look at the tour set `PhoneUi.Tour31OffForTests`.
- "Mixes" tab (`PhoneUi.Mixes.cs`): `MixesView` (31k), a new mix (32k: the newest / by word → `RuleView` 31l with
  the word hints `WordHintsRow`, creating with "Create", editing applies each change at once; «Вибрати» → `PickView`
  32m: the channels' galleries with one `LocalSelection`, «Готово» makes a static mix, none → an empty one), `MixPageView` (31m: rule / way of placing, the
  count and the screen chip, the colour and orientation filters, a virtualized grid of rows of three; not downloaded —
  Telegram's thumbnail and a pill), `MixViewer` (31n: never sets by itself; "Set…" 31o with the warning 31o2 when a
  screen loses its mixes, "To mix" 31p, "Save" → `AppHost.SaveToGallery`, "More" 31q: remove from the mix with
  "Undo" (an automatic mix's picture is excluded, undo un-excludes it), hide everywhere → `Screens.PictureHiddenAsync`).
  The way of placing of a mix is applied to the picture a screen took from it at once (`Screens.FitChangedAsync`).
- "Channels" tab (`PhoneUi.Channels.cs`): `ChannelsView` (31s: the sync's state, "Update", rows with "N pictures in M
  mixes" — `ChannelsView.InMixes`), `ChannelMixPageView` (31t) around `GalleryView(onlyChannel)` with a
  `GalleryView.LocalSelection`: no ticks of the engine's "Selected" — a tap opens the picture's menu (`TileTapped`:
  view, Set…, to a mix, save, hide), a long press or ⋮ starts choosing several (the page's own bar, the tabs give way
  to "Add to mix… (n)" → sheet 31t3 → `MixStore.AddUpTo`, "Undo" → `MixStore.Unadd`); a pill marks pictures that are in
  a mix (`GalleryView.InMix`); the colour filter is `GalleryView.ExtraFilter`. "Add from channels" of a static mix opens
  a channel's page choosing, with that mix ticked.
- Editing mixes and screens does not sync: `WallpaperEngine.WantedChanged` (raised by `MixStore.PicturesChanged`, not
  by a new name or way of placing) starts a **light run** — the downloads of what is wanted now, and the history of a
  channel only when a rule wants older posts than its index has (and its start is not reached); the schedule's last
  sync stays. A sync running meanwhile does the light run after itself. Labels of hand-kept pictures stay
  (`WallpaperEngine.KeptPictures`).
- Settings with screens (31u): no "Wallpapers" group; "Show tips again" (the view's and the choosing hints); the
  hidden Diagnostics has the update channel (31u3: stable / beta / dev, `Updater.ChooseChannel`, a check right after).
- Notifications (0.3.1, `Platform/AndroidNotifications.cs`): channels `laterna.new` / `laterna.updates`, private on the
  lock screen with a public version "Laterna", immutable PendingIntents to `MainActivity` (extra `laterna.open`), small
  icon `ic_stat_laterna`. `WallpaperEngine.NewPictures` (posts newer than the last sync, by channel; never a first scan
  or the deep index) → «Нові шпалери» unless the app is on screen, the switch `TwpSettings.NotifyNew` is off, or it is
  the first sync after an install/update (`notify-version`). `Updater.Changed` → `Available` → «Нова версія» once per
  version (`notify-update-<v>`). POST_NOTIFICATIONS is asked only from the offer card 32t (`notify-offer.done`) or a
  switch (`AppHost.AskNotifications`; refused → `notify-asked`, the switches off with «Відкрити налаштування Android»).
- Settings 0.3.1: «Місце на телефоні» (`Engine.CacheBytes()`, `Engine.IndexSize`), «Очистити кеш»
  (`Engine.ClearCache(keep)` keeps the pictures on the screens and the next three of each queue), «Пройти тур знову»
  (off with 19+ mixes), «Почати з нуля» in Diagnostics (`PhoneUi.StartOverAsync`: no mixes, screens `None`, nothing
  hidden, the cache emptied, the four default channels; the session, the index, the language and the theme stay).
- The filter strip (`FilterStrip`, 32n): «Колір ▾» (the colour sheet), «Орієнтація ▾» (`PhoneUi.ShowOrientationMenu`)
  and, on a channel's page and «Вибрати», «Альбоми / Кожна»; a mix's page has the first two only.

### Downloads ahead on Android (0.3.2)

- `WallpaperEngine.Fill.cs`: with `Wanted` set (a phone), `DownloadOrder` = what the screens want, then the first
  `ReadyPictures` (50) of every channel's index, then (background) the rest up to `ChannelPictures` (500) — each part
  with the channels in turn, newest first; `Fitting` keeps that order within the cache limit (10 GB by default).
- The sync downloads the first two parts (`AutoSyncAllowed` is true while a channel is not ready, so the first load and
  the tour work on mobile data); the deep run (`RunDeepAsync`) calls `FillSomeAsync` between its rounds of pages:
  `FillBatch` files at a time, only under the network rule as set (`StrictSyncAllowed`), never below
  `FreeSpaceReserve` (1 GB) free, stopping on FLOOD like the index. `Fill` (`FillStatus`) is what the banner shows.
- `IsReady(channel)`: its first 50 (or all, when it has fewer and its index is complete) are in the cache and made into
  masters; sticky until the channel is removed or reset. `Screens.PicturesOf` takes only ready channels; the UI greys
  out the others in a rule and «Вибрати».
- `TrimChannel` / `TrimAll`: beyond 500 the oldest leave the index (`ImageIndex.RemoveImages`, the bookmark moves up)
  and the cache (`ImageCache.Remove`, with derived files and the masters record); `KeptPictures` (picked by hand, a
  screen's history and single picture) are never removed and stay beyond the count.
- `DownloadOneAsync` tries a file twice when the connection drops (`DownloadAttempts`), then lets the sync back off.
- `Downloaded` (engine event) → `Screens.FirstIfNoneAsync`: a screen on mixes without a picture gets its first at once.
- `UiWatchdog` (App): a background thread posts to the UI every second; a block over 2 s is logged with the page and
  the engine's state once the UI answers. `AppController` coalesces `StatusChanged` to at most one UI update a second.
- Android master copies: JPEG and lossy WebP at `AndroidMasterCopy.LossyQuality` (95), PNG / lossless as they are.
- A post that is gone (or a file too large) is not asked for again in the app's run (`_unfetchable`): a gone post leaves
  the index, and neither holds a channel's readiness. A phone never reads older posts than its 500 (`NeedsOlder`),
  and the files of `KeptPictures` (and each screen's planned next) are never evicted by the downloads.
- A broken Telegram client (`WTelegramSource.IsPoison`: the library's session JSON writer failed, or the session's
  store was closed under it) raises `Broken`; `AppController.RenewSourceAsync` opens the saved session again in a new
  client, moves the engine to it and closes the old one (at most once a minute; a later break is put off, a failure
  tried again in a minute). `ChannelProblem.Failed` shows «Не вдалося оновити — спробую ще» (Warn), no tab badge.

### Updates on Android (stage 3, I5)

- The same `Updater` and `GitHubReleaseFeed` as on Windows, platform `"android"`, **`downloads: false`**: `Pick` takes the
  release with `Laterna-<v>-android.apk` and its `.sha256` (stable sees stable, an rc pre-releases too), and the state
  becomes `Available` (version in `update.json`, shown again after a restart) — nothing is downloaded, no
  `REQUEST_INSTALL_PACKAGES`. Test APKs and builds without built-in keys ask nothing (`IsTestBuild`), "Check for updates"
  off asks nothing.
- When: at start and every 3 hours (`Updater.CheckInterval`; was once a day) by the pages' tick (`AppController.CheckForUpdate`), and after the background sync job
  (Wi-Fi). `CheckIfDueAsync` keeps it to once in 3 h (`Updater.CheckInterval`) (an hour after a failure).
- UI: the home banner 14j (`BannerWanted`: available and not dismissed; × → `Updater.Dismiss`, kept in `update.json`
  until a newer version) and About 16k (`upd.available` + "Release page"); both open `Updater.ReleasePage(v)` =
  `https://github.com/mrkaktuz/Laterna/releases/tag/v<v>` in the browser.

## Self-update (stage 2, `Twp.Core/Update`, `Twp.Desktop/Platform/ExeSwap.cs`)

- **0.3.x (Android only)**: a release has the APK and its `.sha256` only (the Windows package is built for 0.2 tags
  only; Windows jobs do not hold a release back). A `-dev` tag is published at once; `-beta` and stable stay drafts.
  A phone downloads the found version's APK when "Update" is tapped (`Updater.DownloadPackageAsync`: progress, SHA-256
  against the release's `.sha256`, `update/Laterna-<version>-android.apk`) and hands it to `PackageInstaller`
  (`AndroidInstaller`; `REQUEST_INSTALL_PACKAGES`; "Install unknown apps" asked the first time; no confirmation on
  Android 12+ once Laterna installed itself — `USER_ACTION_NOT_REQUIRED`; `InstallStatusReceiver` shows the system's
  confirmation otherwise).

- **Channels (0.3.0)**: the version's suffix is the channel (`ReleaseChannels.Of`): `X.Y.Z` — stable (a GitHub release),
  `X.Y.Z-beta` — testers, `X.Y.Z-dev` — the developers (both GitHub pre-releases; a draft with a suffix is created as a
  pre-release). One version may be published on several channels (separate builds of one commit). A build takes its
  channel and the more stable ones (`ReleaseChannels.Takes`: stable ← stable; beta ← beta, stable; dev ← dev, beta,
  stable), newer by X.Y.Z only (the same version on another channel is no update), and only releases whose GitHub
  pre-release flag says what the tag says; of one newer version on several channels the own one is taken. The
  install keeps its channel from its first start (a dev install updated by a stable build stays on dev). Diagnostics
  can choose another channel (`Updater.ChooseChannel`, kept in
  `update.json` as `channel`; the log says "Update channel: …" at start). Builds of the earlier scheme (0.2.0-rc.N)
  keep their rule: a pre-release takes any newer release or pre-release (they reach 0.3.0 on any channel).

- **When**: the controller's tick (also after a failed engine tick) asks `Updater.CheckIfDueAsync` — online only, at
  most once in 3 h after a check that got an answer, and an hour after a failed one (the time is kept in memory and
  in `update\update.json`, so neither restarts nor an unwritable file add checks; a time in the future counts as due). Nothing at all when
  "Update automatically" is off, or for a test build: version with `-test.`, or no built-in API keys (the "nokeys"
  artifact, local builds).
- **Where**: `GitHubReleaseFeed` — the repository is the constant `mrkaktuz/Laterna` (not from settings, environment or
  arguments); anonymous `GET https://api.github.com/repos/mrkaktuz/Laterna/releases?per_page=20` (User-Agent `Laterna/<version>`,
  no token), then the assets. Allowed hosts (every request and every redirect hop, https on port 443 only):
  `api.github.com`, `github.com`, `objects.githubusercontent.com`, `release-assets.githubusercontent.com`. Redirects are
  followed by hand (≤ 5). Limits: API answer 2 MB, `.sha256` 1 KB, zip 250 MB, `Laterna.exe` inside 400 MB; 30 s for the
  headers, 60 s without bytes. A private repository answers 404: "no releases", not an error.
- **What**: the newest release above the running version of the same kind (stable → stable only; `-rc` → also
  pre-releases); drafts and tags that are not `vX.Y.Z[-pre]` are ignored; never the same or a lower version. Asset
  `Laterna-<version>-win-x64.zip` and its `.sha256` (`<64 hex>  <file name>`, as the release job writes it); a release
  without both (still uploading, another platform) is skipped; asset URLs must be under
  `github.com/mrkaktuz/Laterna/releases/download/`. The zip is downloaded to a `.part`, its SHA-256 must match, only the
  top-level `Laterna.exe`, `LICENSE.txt` and `THIRD-PARTY-NOTICES.txt` are unpacked (sizes limited while unpacking), their
  hashes go to `ready.json`. Any failure is a WARN and the "Error" state. Switching "Update automatically" off cancels
  a running check or download and removes a downloaded version. The `.sha256` guards against a damaged download, not
  against someone who can publish releases in the repository: immutable releases and a tag ruleset are set before
  the repository goes public; a signature of our own (Ed25519, public key in the exe) is a later option.
- **Install**: the running exe is never renamed under itself — a single-file app still reads its own file while it
  runs (found on CI: the old process crashed with FileNotFoundException right after the rename). At the next start
  `Program.Main` (before any UI; only the published single-file `Laterna.exe`) starts the downloaded exe from `update\`
  with `--finish-update <path of Laterna.exe>` and ends; the tray item "Update to X and restart" does the same and quits.
  The downloaded exe waits ≤ 60 s for the single-instance lock (the old process ends), checks that it is exactly the
  version and SHA-256 that `ready.json` describes, copies itself next to the app as `Laterna.new.exe` and checks the copy,
  then two renames in the same folder: `Laterna.exe` → `Laterna.old.exe`, `Laterna.new.exe` → `Laterna.exe` (a failure renames the old
  one back). The license and notices files are replaced only if missing or recognizably Laterna's (same first line). It
  starts the new `Laterna.exe` with `--after-update` and ends; on any problem it starts the existing `Laterna.exe` instead, so
  the app keeps running. No loops: a process started with `--after-update` never starts an install; every start that
  hands over to the downloaded exe is counted in `update\update.json`, and after two for the same version (it crashes,
  or the folder is read-only; a count that cannot be saved means no hand-over at all) the version is given up — forgotten, recorded as failed (not downloaded again; a newer
  release is), About shows "Error". The installed version clears the count and removes the downloaded exe after its
  first good tick. Manual way back if a start is cut between the two renames: rename `Laterna.new.exe` (or
  `Laterna.old.exe`) to `Laterna.exe`. `Laterna.old.exe` is removed only after the new version's first tick went fine, and only if
  `update\swapped.txt` says we made it (an install itself replaces any `Laterna.old.exe` in the app folder, since the
  rename needs the name; manual way back until then: rename it to `Laterna.exe`). `%LocalAppData%\Laterna` is not touched; the
  autostart entry keeps its path.
- **Tests**: `UpdateTests` (Core: versions, choice, checksum, limits, hosts, redirects), `ExeSwapTests` (Windows), and
  the CI step "Update test — A updates itself to B": two builds made with `-p:TwpUpdateTestFeed=true` (the only builds
  that accept `--update-feed <folder>`; the release job passes `false`), A downloads B from a local folder, installs
  it on its next start, B runs, the data folder is unchanged and `Laterna.old.exe` is gone.

## Android build (stage 3)

`src/Twp.Android` — the Android head: one Activity (`MainActivity`; a phone portrait, a tablet turns — see "Phones and
tablets" below), the shared UI in a single view
(`ISingleViewApplicationLifetime`), Android 13+ (minSdk 33), target API 36. It is **not** in `Laterna.slnx`: the other
jobs and hosts would need the Android workload. The shared projects are referenced RID-neutral
(`GlobalPropertiesToRemove="RuntimeIdentifier;SelfContained"`); their RID set (Directory.Build.props) includes
`android-arm64;android-x64`, the Windows head and its tests keep `win-x64`.

- Tools: `dotnet workload install android`, JDK 17, Android SDK (platform 36, build-tools 36). On a dev machine pass
  `JavaSdkDirectory` / `AndroidSdkDirectory` (or `JAVA_HOME` / `ANDROID_HOME`). The ubuntu runners have JDK and SDK.
- Builds:
  - test: `dotnet build src/Twp.Android -c Release` → `yydev.laterna.test-Signed.apk` (applicationId `yydev.laterna.test`,
    installs next to the release app). Debug builds use fast deployment: their APK has no assemblies.
  - release: `-p:TwpAndroidRelease=true` → `yydev.laterna`, left unsigned (signed by the separate step below).
  - Both have arm64 and x64 (phones, emulators): one set of RIDs keeps one restore graph and one lock file.
  - `versionName` = the version, `versionCode` = MAJOR·1000000 + MINOR·10000 + PATCH·100 + (rc number 1–98 | 99 for a
    release and its `-beta` / `-dev` builds | 0 for a test build) (`AndroidVersion.targets`): 0.2.0-rc.4 = 20004 <
    0.2.0 = 20099 < 0.2.1-rc.1 = 20101; 0.3.5-dev = 0.3.5-beta = 0.3.5 = 30599 (one version on several channels is one
    code: a stable build installs over the beta of the same X.Y.Z).
    A release tag (0.3.0) is `vX.Y.Z` (stable), `vX.Y.Z-beta` or `vX.Y.Z-dev`; `vX.Y.Z-rc.N` (N 1–98) only below
    0.3.0 (CI refuses any other; the build fails on rc.0 / rc.99+).
- Signing is never part of the build: the packages' build code (MSBuild tasks of Avalonia, SkiaSharp, AndroidX…) must
  not see the release key, and build processes outlive their step. In CI the release APK is built unsigned in one job
  and signed in the next (`sign-android`): a fresh VM where no dotnet and no package code runs, the only job with the
  key; it checks that the APK is the very one built (SHA-256). The script:
  `tools/android-sign.sh <unsigned.apk> <signed.apk> [abi]` keeps one ABI (the release ships `arm64-v8a`: the build
  makes arm64 + x64 so one restore graph serves both), aligns for 16 KB pages, signs with `apksigner` (key in
  `TWP_ANDROID_KEYSTORE_FILE`, alias and passwords in `TWP_ANDROID_KEY_ALIAS` / `TWP_ANDROID_STORE_PASS` /
  `TWP_ANDROID_KEY_PASS`, read from the environment, never on a command line; v4 signature off, so no `.idsig`) and
  verifies, also that the native code of the kept ABI is there. A release build leaves
  only the unsigned `yydev.laterna.apk` (its debug-signed copy is deleted).
  - **Release key** (owner, once, **outside the repository folder**: `*.keystore` / `*.jks` are ignored and CI fails on
    any committed one): `keytool -genkeypair -v -keystore ~/laterna-release.keystore -alias laterna -keyalg RSA -keysize 4096
    -validity 36500 -dname "CN=Laterna, O=YYdev"` (JDK; `-dname` so keytool does not ask for a name — the certificate
    is public in every APK forever, only the pseudonym goes there). Two offline copies: a lost key = no update over the installed app, ever. **Not stored in
    GitHub while the repository is private**: on the free plan the `release` environment is only a label and its
    "environment secrets" would be repository secrets, seen by every workflow of every branch. Until then a tag builds
    no APK (the signing job says so); the Windows release does not wait for it. After the opening it goes to the
    environment `release` of the public repository (set up when it goes public): `TWP_ANDROID_KEYSTORE` (the file, base64),
    `TWP_ANDROID_KEY_ALIAS`, `TWP_ANDROID_STORE_PASS`, `TWP_ANDROID_KEY_PASS`. Its certificate's SHA-256
    (`apksigner verify --print-certs`, not a secret) goes to `src/Twp.Android/release-cert.sha256`; `sign-android`
    refuses an APK signed otherwise. `build-release-android` checks `versionName` = the tag and `versionCode` by the
    scheme above. A failed Android build stops the whole release (Windows too); a missing key does not.
  - **Test key** (optional, owner): a separate keystore (never the release key) as repository secrets
    `TWP_ANDROID_TEST_KEYSTORE`, `TWP_ANDROID_TEST_KEY_ALIAS`, `TWP_ANDROID_TEST_STORE_PASS`,
    `TWP_ANDROID_TEST_KEY_PASS`, so every keyed test APK from main updates the previous one; without it the runner's
    debug key. Signed in the build job (a separate step, but the same VM): acceptable for a test key only, never for
    the release key. Deleted before the opening together with `TWP_API_*` (the public repository makes no keyed test build).
- Checks (`tools/check_apk.py`, CI job "Android head"): native libraries 16 KB aligned (Android 15+ devices with 16 KB
  pages); the masked keys — a build with random marker keys and uncompressed assemblies shows no marker as text;
  `selftest` holds the traps.
- CI: every push — the test APK without keys (artifact `Laterna-test-android-nokeys`) and the checks; push to main of the
  private repository — the keyed test APK (`Laterna-test-android`); tag or by hand — the emulator smoke test on API 33
  to 36 (`tools/android-smoke.sh`: installs, starts, alive after 10 s, no crash in logcat, screenshot); tag — the
  release APK `Laterna-<version>-android.apk` + `.sha256` in the draft release.
- Who runs what: a developer — debug builds (`dotnet build src/Twp.Android -c Debug`, a compile check; their APK has no
  assemblies, fast deployment) and, with an emulator or a phone, `dotnet build -t:Run`; CI — every APK anyone installs
  (test and release), the APK checks, the emulator smoke test; the owner — the release key, the release, the manual
  runs on his phones.
- Emulator locally (a machine with KVM / Hyper-V): `sdkmanager "system-images;android-36;google_apis;x86_64"`,
  `avdmanager create avd -n twp36 -k "system-images;android-36;google_apis;x86_64"`, `emulator -avd twp36`, then
  `tools/android-smoke.sh <apk> <out dir>` or `adb install`.
- a Linux dev machine: JDK and SDK in `~/.local/share/twp-android` (user only), debug builds for a quick compile check (~40–80 s).
  Release builds (trimming) need more memory than the shared server has: CI only. No `/dev/kvm`: no emulator there.


### Phones and tablets (stage 5)

- **Device class:** a tablet when the display's shorter side is at least 600 dp (`Twp.Core.Platform.ScreenClass`; on
  Android the display is `WindowManager.MaximumWindowMetrics`, not the window — a split screen or a free window keeps a
  tablet a tablet). Decided at the start and at every configuration change (a foldable opened or closed); logged as
  "Device class: phone|tablet (display N dp, window M dp)".
- **Orientation:** the activity is declared whole in `Properties/AndroidManifest.xml` (not by `[Activity]`, which would
  replace nothing a template declares), with no `screenOrientation`: the system resolves a manifest resource without the
  screen's width (CI 03.12: `@integer` from `values` / `values-sw600dp` gave a tablet started in landscape a portrait
  request for its first ~2 s). The code asks before the window (`OnCreate`, before `base`) and at every configuration
  change, only when it differs: a phone portrait, a tablet the system's (the rotation lock included). The compromise:
  a phone started while held in landscape with auto-rotate on may show the system's starting window in landscape for a
  moment before the portrait (the smoke test keeps that first frame and the events as facts; the app must end in
  portrait). Phones are mostly held upright; a tablet held in landscape is the common case. Not tried:
  `screenOrientation="behind"` (follows the launcher, which differs between makers).
- **The platform's orientation (T3):** `TwpSettings.PlatformOrientation` — portrait on a phone, landscape on a tablet:
  set at the start (`AndroidApp`, from the display) and again when the device class changes (`MainActivity`, a
  foldable). It is what is new that takes it: a channel's source, a new mix's rule (`PhoneUi.ShowRule`; `MixRule`'s own
  default stays portrait — stored rules always write the field, Core's tests make phone rules), a new installation's
  set. The tour checks it: step 2 «Горизонтальні» (`tr.c.land` / `tr.e.land`), step 3 landscape pictures (`tr.c.pickLand`
  / `tr.e.pickPort`) from any channel (`tr.s3c1`: the starting channels have few landscape pictures — wallpapers 0,
  androidwalls 8, vizualhub 12 of the first 50 photos, the public web view, 04.12.2026).
- **Turning an emulator:** `adb shell cmd window user-rotation lock N` (the window manager's lock); `settings put system
  user_rotation` alone left the tablet emulator at ROTATION_0; `monkey` (a start "as the launcher") unlocks the
  rotation — its one event may be a turn — so the tablet script starts the app with `am start` and locks again after it. A tablet's natural position may be landscape
  (`pixel_tablet`: 2560×1600 at rotation 0), so `tools/android-tablet.sh` takes landscape and portrait from the display's
  size at rotation 0. Its verdicts come after every fact is kept: the lock took (`mUserRotation`, else the emulator is at
  fault); no crash in any step (each step's log is kept before the next `logcat -c`); the app in portrait, then in
  landscape, in the same process, the activity not made again; a cold start in landscape is landscape from the first frame
  and asks for no orientation; the probe's `requested` and `manifest` are `Unspecified` (a screenshot is the display: a
  system that ignores the app's request would turn it anyway). The phone smoke test also checks the lock took before
  "stays in portrait", and starts the phone cold in landscape.
- **Wallpaper on a tablet in CI (T2a):** the probe's coded grid (`SelfChecks.ProbeGrid`: 2400×1000, 1000×2400, 16:9,
  9:16 with "Fill"; 2400×1000 with "Fit" and "Stretch") is set by the app in each position (a set that failed fails the
  step); `tools/probe-grid.py` reads the screenshot (pure Python). The position it was set in, home and lock, must show
  it right: Fill — the middle at proportions 1.00 ± 0.02 and 0.97–1.15 of the cover (the home screen zooms by ~1.10; a
  frame made for the other position shows at 2.5–4.5); Fit — every step in the middle at 0.97–1.15 of the fit;
  Stretch — every step over the whole screen. The lock screen (a swipe lock is switched on for it) tints the picture, so
  it is read by the steps' edges (`--edges`: their spacing is the scale, their phase the middle); one too narrow to read
  there (Fit in portrait: a strip over the blur) is a fact. The other
  position after a turn is kept as a fact (option A of П7). "Next" (`selftest next` after `seed`) in landscape, again,
  and after a turn: changed, at most one decode each, the time a fact. The wallpaper self-check (a 6000×3990 PNG) runs
  in both positions; the app samples its own PSS every 100 ms (≤ 450 MB). Note: in portrait that picture is decoded at
  1/1 and handed to the system as it is (`SetFile`, the system decodes it in its own process), so the PSS there says
  little; the app's own decode is in landscape (1/2). Its 10 s limit is the phone's (I3.2) — on a tablet the time is a
  fact. Ready files and the prepared-ahead key carry the frame (`IWallpaperSetter.FrameKey`; `TabletPrepareTests`): a
  turned tablet with the player open prepares the pictures around again. `selftest ready` proves a ready file per
  position on the device: prepared in landscape, set there (no decode, from the ready file), turned and set (one decode),
  set again (none). A set reads the display afresh (`DisplaySize(fresh: true)`); other callers (a pass over the masters)
  may take it from a half-second cache.
- **No new activity on a turn:** `configChanges` include `orientation|screenSize|screenLayout|smallestScreenSize`; a turn,
  a split screen or a foldable only changes the window's size and the shared UI is laid out again (headless:
  `TabletT1Tests` — the tab, the page stack, a sheet and its text, choosing with ticks, a question, a step of the tour
  through 1280×800 ↔ 800×1280 ↔ 360×800 and 599 / 600 dp).

## Generated files

- `src/Twp.App/Resources/Ui.resx`, `Ui.uk.resx` ← `docs/design/strings.js` (designer's single source): `python3 -I tools/strings_resx.py`.
  Plural forms (uk one/few/many, en one/other) and app-only strings are defined in the script.
- `src/Twp.App/Assets/Icons.axaml` ← icons in `docs/design/prototype.html`: `python3 -I tools/icons_axaml.py`.
- CI fails if the generated files are not up to date.
- `src/Twp.Desktop/Assets/tray-*.ico` are copied from `docs/design/icons/` (made by the designer's `tools/icons.js`):
  4 states × 2 taskbar themes, plus `tray-sync-{light,dark}-{0…7}.ico` — the 8 frames of the turning sync icon
  (16/20/24/32/48 px each). `SyncIndicator` (Twp.App) shows them every 100 ms while the engine syncs, at least 1 s,
  and stops its timer otherwise; the same indicator puts "Updating…" in the window's status card.


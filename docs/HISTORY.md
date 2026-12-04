# History

## Unreleased

- 0.4.0 (in progress, stage 5 — tablets; T0–T1): a tablet (the display's shorter side ≥ 600 dp) turns with the system,
  a phone keeps portrait; the code asks for the orientation before the window (a manifest resource was read without the
  screen's width — a tablet started in landscape asked for portrait first); a turn, a split screen or a foldable
  does not make the activity again (the state lives through it). CI has a tablet emulator (API 34–36) with a probe of
  the facts (turned by the window manager's lock: the settings key alone did not turn it; a crash in any step, the process
  kept through a turn, a cold start in landscape), and checks that a phone stays in portrait, also when started in
  landscape (its first frame may be landscape for a moment — a compromise, see DEVELOPMENT). T2 (in progress): masters on
  a tablet cover a square of the longer side (both positions); a tablet's wallpaper is made for its position at the time
  (a grid probe in CI showed Android 14–16 keep one picture and show a wider one from its left edge). T3: what is new on a
  tablet takes landscape pictures (a channel, a mix's rule, a new installation's set); the tour on a tablet asks for
  landscape (three from any channel — the starting channels have few).
- 0.3.7 (beta, Android; the owner's wishes during the 0.3.6-beta run): a tapped «Нові шпалери» opens that channel
  when the new pictures came to one channel, «Канали» when to several (a channel removed meanwhile — «Канали»). After
  the notifications' card, «Шпалери» offers once «Міняти шпалери вчасно?» — «Дозволити» opens Android's dialog for
  background work without battery limits (as the row in Settings does); «Почати з нуля» offers it again. A notification
  tapped while Laterna was not running opens its page once the app is up (for 2 min). CI keeps fewer artifacts for less
  time (the free Actions storage counts the public repository too); the smoke test reads a cut log again. Reviewed
  (security, QA, privacy policy).
- 0.3.6 (beta, Android): background work and Android 13. The owner's log showed no wallpaper change from 23:53 to
  06:09: Android held the periodic job back (the app's standby bucket, Doze). Now also an alarm Android may let go off in
  Doze (`setAndAllowWhileIdle`) at the screens' next change asks for an expedited job; it is set again after each
  change and after a reboot or an update (a boot receiver); a change that is due but did not happen is tried again in
  15 min. Settings → «Робота у фоні»: «Без обмежень батареї» (Android's own dialog) and «Працювати постійно» (off by
  default; a specialUse foreground service with a quiet notification — the wallpapers change on time and at once after
  an unlock, the download's progress goes into the same notification). The screen's signals leave nothing in the log
  unless a wallpaper changes. The cuts of the Telegram connections: twice in the owner's log they came ~5 s after the
  background work ended — perhaps Android cutting a background app's network; not confirmed. Android 13 or newer (was 15; the emulators of CI: 33–36). A client that
  broke during the sign-in is replaced; a sign-in whose session could not be promoted is renewed from its own file. A
  tour error stays on the card it is first shown on (a race of 0.3.5). Taps in a dev log name the control, not its
  template's part. One activity (singleTask): on Android 13 a second start made a second activity that took the shared UI
  from the first, and the app crashed; the same when it was opened again right after "Back" (the old activity was still
  closing) — now the new one takes the UI from it. The smoke test turns «Працювати постійно» on and off. A picture
  queued for its master copy just as the previous work ended was left an original until the next one came. The library's lines that
  could name the account are left out of the log. Reviewed (security, privacy policy).
- 0.3.5 (dev, Android): the notes of the 0.3.4-dev run and a tester's. The download in the background is also an
  ongoing notification in the shade («Докачую картинки», N of M · @channel, a bar; a quiet channel of its own) — a
  dataSync foreground service, so Android keeps the process while pictures come; it starts with the app on screen
  and stops when the download ends or waits (Wi-Fi, space); Android 15 limits it to 6 h a day. A client made for a
  sign-in is watched too: when it broke, no new one was made and every request failed until a restart («cannot show
  the pictures»). A repeat tour («Пройти тур знову») counts only the mixes it makes («Чорно-білі 2», «Вибрані 2») —
  it no longer skips its steps — and step 5 wants the tour's own mixes. The tour's errors have their own text (no
  longer the card's) and go with the card. A picture taken out of a mix a screen follows leaves the screen (it moves
  on) and its "Back". The new mix sheet keeps «Що брати» while the keyboard is open. The tips stay (no «Показати
  підказки знову») and there are six more (Wallpaper, Channels, Mixes, a mix's page, a rule, Pick). The screen cards
  say «Добірка: …». The log follows the build — dev: everything and every tap (a name, never typed text) and the
  connection events; beta: the app's events; stable: the start, warnings and errors — up to 50 MB (two files of
  25 MB), saved as a stream. A tour card is never narrower than 1 px (the window comes back as 1×1 for a moment).
  Not reviewed by the team (owner's call: speed).
- 0.3.4 (dev, Android): more notes of the 0.3.2/0.3.3 run. A cut file transfer no longer resets the whole Telegram
  client (that cut every other transfer too) — only the file is tried again, and a sync goes on past a file cut twice
  (it gives up only when files are cut one after another); the log says when Android's default network changes (Wi-Fi /
  mobile, metered, validated, VPN), and such a change lets the background download look again at once. The tour: the
  card over a sheet stays open while typing; a channel getting its first pictures cannot be opened through the dimming;
  a page the step does not lead to is closed (no dead end on a channel's page); Home's order «Випадково» is checked. The
  first load shows the channels' photos (asked once each channel is read). The download banner says «downloading» while
  a new channel's first pictures come, «waiting for Wi-Fi» only when nothing comes; a tap on it explains what it is. The
  gallery follows the engine at most once a second (tiles blinked); the view shows its pictures again after the whole
  screen; inside an open album there is no «Альбоми / Кожна». Not reviewed by the team (owner's call: speed).
- 0.3.3 (dev, Android): the notes of the 0.3.2-dev run, quickly. The first load takes two channels (@wallpapers,
  @androidwalls) and 25 pictures of each — the smaller of their newest 50 first (a channel of large originals held it
  for many minutes); a channel is ready once they are downloaded (the master copies come after); after two minutes
  «Почати зараз» starts the tour anyway; a large file's megabytes are shown; the channels' photos at once. After the
  tour of a new install (or its skip) @asichakdesign and @interfacexforge are offered («Додати обидва» / «Не зараз»).
  A Telegram error about one file no longer stops the whole sync (it backed off for minutes and failed again); the
  self-update's download no longer floods the page with its progress (the app looked frozen after it); the update's
  offer is on «Канали» and «Добірки» too. Not reviewed by the team (owner's call: speed).
- 0.3.2 (in work, Android): the notes of the 0.3.1-dev run. **Pictures downloaded ahead** — up to the 500 newest of
  each channel (the deep index stops there; an index of 0.3.1 is trimmed), with their master copies (JPEG at 95, PNG
  stays PNG); a channel is used by mixes, «Вибрати» and a rule's channel list once its first 50 are here («Готую перші
  картинки: N з 50»); the sync brings those on any network, the rest come in the background between the deep index's
  pages under the network rule, a free-space reserve of 1 GB and the cache limit (10 GB on a new install). Older
  pictures beyond 500 leave the index and the cache, except those picked by hand or kept by a screen. A banner on the
  three tabs shows the background download (paused for Wi-Fi / Telegram, low storage, full cache); × hides it until the
  download ends. A cut connection retries that file once before the sync gives up. **The first load** waits for the
  first 50 of every channel (or a channel that cannot be read) and shows each one's progress, at least 1.5 s; the tour
  waits for @vizualhub's 50 in step 1; skipping the tour of a new install adds @vizualhub quietly. **A screen set up
  before its mix had a picture here** gets the first one as soon as one is downloaded («Готую першу картинку…» until
  then), not at the next scheduled change. **The tour**: every step starts with what it is and why; the card over a
  sheet or a form sits at the top, open, and the sheet or the page starts under it (one line while the keyboard is
  open); no keyboard in «Нова добірка»; buttons named as they read; step 3's tab sub-step has its own line; Home is
  checked for "every hour" so the lock screen's text never contradicts its check; the old «Перша шпалера» page no
  longer opens after the sign-in. **Fixes**: «Пропустити тур» was cut; the tour's card jumped to the corner while a
  channel was indexed (the index line is updated in its row, a target not laid out yet keeps the card's place); the
  filter row was shown twice on a channel's page and «Вибрати»; holding albums ticked them unseen; the view did not
  answer a finger (taps and holds by the point, not "pointer over"); leaving a tab closes the pages opened in it; the
  albums toggle's frame; the "not downloaded" badge's arrow centred; a mix's page follows the downloads; the pages
  follow the engine at most once a second (and the channels' list counts each mix once); a UI-thread watchdog logs a
  freeze over 2 s with what was going on; a channel's words are worked out once at a time; dark coloured pictures and a
  small vivid spot on grey are no longer "black and white" (labels made before stay until the picture is labelled
  again). A Telegram client that cannot save its session any more (every call failed until the app was killed) is
  replaced by a new one on the saved session; a channel's failed update says «Не вдалося оновити — спробую ще» (not
  «Канал не знайдено», no dot on the tab). A post deleted in its channel leaves the index at its first failed
  download (asked once); a cache too small for a channel's 50 makes it usable with what fits; the first load warns
  when the phone has less free space than the first pictures need. Not in 0.3.2: tracking edited posts (0.3.3); handling the colour change of a new wallpaper without Android
  making the page again.
- 0.3.1 (in work): a **deep index** — after a sync the app reads each channel's older posts (no files, only the posts
  and their tiny previews) until it knows its 1000 newest pictures, its start or 3000 posts, at most one request every
  1.5 s; it goes on after a restart and waits out Telegram's pauses. A channel's page shows all of them at once, so its
  colour and orientation filters work over the whole channel; older pictures still come page by page, below a line
  «Далі — старіші дописи з Telegram». «Індексую… знайдено N» / «Індекс у черзі» on the channel's row and page. Word
  hints count the whole index (for a rule over several channels, together). A channel removed from the list loses its
  index.
- 0.3.1 (in work, Android): **no built-in mixes** — a new install has none and four channels; a **tour** after the first
  load leads through the app with the person's own taps: add @vizualhub, make «Чорно-білі» (a rule) and «Вибрані»
  (pictures picked in the channels — the new «Вибрати» way of a mix), set «Вписати» for one, put one mix on the home
  screen and the other on the lock screen with another order and interval. It checks each form and says what to fix;
  it can be skipped (it asks first) and taken again from the settings. The first load shows the channels being read,
  without the tabs or the gear. Updating from 0.3.0-dev, the three built-in mixes become own ones (same names, content,
  rules and screens). «Нова добірка»: Нові / За словом / Вибрати; word hints under "By word" from the channels' whole
  index; one filter strip «Колір ▾ | Орієнтація ▾ | Альбоми / Кожна» on a channel's page, «Вибрати» and a mix's page
  (without albums there); the choosing bar is an ordinary page bar.
- 0.3.1 (in work, Android): **notifications** — «Нові шпалери» (one after a sync that brought new posts; not the first
  sync of a channel, not the deep index, not the first run after an update, not while the app is on screen) and «Нові
  версії» (once per version); local, no server; the permission is asked only from a card on «Шпалери» (once, after the
  tour) or from a switch in the settings; refused in Android → the switches say so and open Android's settings. On the
  lock screen a notification shows only "Laterna". **Settings**: «Місце на телефоні» (the pictures against the limit,
  the index) with «Очистити кеш» (the pictures on the screens and the next ones stay); «Пройти тур знову»; in the hidden
  Diagnostics «Почати з нуля» (like a new install, signed in). Tracking edited posts moves to 0.3.2.
- 0.3.1 (in work, Android): **master copies** — a downloaded picture is kept scaled down to the screen for "Fill" (the
  same format, nothing the screen can show is lost; a picture not bigger than that stays as it is), so the cache holds
  many more pictures in the same limit. The older cache is done the same way while the app is open. **Save** downloads
  the original again (the file Telegram has). A larger screen gets the originals again.
- 0.3.0 (in work, Android): a new start — three tabs at the bottom (**Channels · Wallpapers · Mixes**; each keeps its
  page, "Back" from Channels or Mixes goes to Wallpapers). **Wallpapers** shows the home screen and the lock screen
  side by side: what is on each now (with a hint of the icons or the clock over it), the mix and how often, the next
  three pictures, Back / Pause / Next, and **Change** (one to five mixes taking turns, Random / Newest first, how
  often; one picture; the lock screen like the home one; off). A new install waits for its first pictures and for two
  black-and-white ones, then offers to start: «Нове з каналів» on the home screen, «Чорно-білі» on the lock screen,
  every 3 hours; a short tour of the tabs follows. A picture's colour is known from the tiny preview that comes with
  each post, so the black-and-white mix fills before the pictures are downloaded (no extra requests). **Mixes**: the
  built-in ones and up to 20 own (by a rule — channels, newest N or by word, orientation, colours, per channel — or
  filled by hand), each with its own way of placing; a mix's page filters by colour and orientation; its view only
  looks (nothing changes on the screens) until **Set…**, which warns when a screen would stop changing; **To mix**,
  **More** (remove from the mix with Undo, hide everywhere). **Channels**: each with "N pictures in M mixes"; a
  channel's page has no ticks — a tap on a picture opens its menu (view, Set…, add to a mix, save, hide), a long press
  chooses several to add to mixes at once (Undo). A card shows "Not from Laterna" when another app set that screen.
  Editing mixes asks Telegram nothing (only downloads); the settings lost the wallpaper group (it is on the cards and
  mixes now) and got "Show tips again". A new version can be installed from the banner (downloaded, checked, Android asks once for the permission).
- rc.13, from a slower phone's log (a 3768×8192 PNG took 7.6–9.2 s per change; the same original was decoded up to
  four times — the wallpaper, the current picture, the side ones, the background): the player shows small copies made
  once per picture (in the background, one at a time), and on Android the next and the previous wallpaper are made
  ready for the screen while the player is open — "Next" hands over a ready file. The copies live with the originals
  (counted in the cache limit, removed with them). About says "© 2026 YYdev".
- rc.12, after the owner's run of rc.11: a channel's page says the number of its pictures in the mix once (with
  "· K hidden"; a second number only when some are not downloaded yet) and has **Remove** (the rows on the home page have
  a chevron and open the page; the only channel cannot be removed); a channel not found or restricting saving opens its
  page with a banner. **Take from this channel** turns a channel off: it gives nothing, is not synced, and what to take
  stays for when it is on again (all off — the player says so). "By word": no word ("#" alone), nothing found and found
  read differently; the most frequent words and tags of the channel are offered without typing (a tap adds one, no
  keyboard); a channel without captions says so. **How to fit** on a phone: Fill (the middle — a wide picture was set
  from its left edge), Fit (over a blurred copy), Stretch; the current picture in the player shows it. Fixes: "Select the
  whole album" lost its tick when ticks were taken off by hand; ⋮ → Clear all left the albums' ticks shown; the ⋮
  menu's note did not wrap. The log tells how many posts of a channel have captions (numbers only).
- rc.11: a tap on the version number in **About** checks for updates at once (when updates are on; the line under it
  shows "Checking…" and the result).
- rc.11, from the owner's diagnostics log of rc.10: the band at the top of a phone's page came from insets taken while
  the window was briefly 1×1 at scaling 1 (right after a wallpaper change) — 128 instead of 45.5 dp; the insets are now
  read again when the scaling or the window's size changes. The running bar of "Looking for new posts" did not move and
  wrote "Looping animations must not use the Run method" into the log; it runs one pass at a time now. A large picture
  (3788×8192) took 5 s to set: after the 2× decode it is scaled to just cover the screen and handed over as a JPEG
  instead of the system's PNG. A remembered Telegram file reference older than an hour is read again before a download
  (the night's sync met FILE_REFERENCE_EXPIRED).
- Android, after the owner's run of rc.9 (rc.10): the player stays and only the channels' list scrolls (the pictures get
  smaller on a short screen); a swipe over the pictures is Back / Next, the picture it goes to grows to the middle;
  **Don't show again** is a crossed eye on the current picture and asks first; "Paused" only in the count line; a side
  picture still being prepared says so; "Setting…" on the current picture while the phone sets the wallpaper. The
  settings and a channel's page apply every change at once (no Save, no question on Back; a typed value a second after
  the last key). "Selected" with no tick / "By word" with no words is allowed: that channel gives nothing; ⋮ → **Clear
  all** on a channel's page clears every tick of the channel. The "taken" marks in "Newest" and "By word" sit where the
  ticks of "Selected" do. The tour is 4 steps (shown again once after the update), and a channel's page has its own
  tour the first time. Hidden **Diagnostics** (five taps on the settings' title): **Save log** to a place you choose.
  Fixed: the keyboard closed after every letter in "By word"; the player's pictures were empty after a new language;
  opening a channel's page removed the other channels' photos (and the home page did not fetch them itself); a tap lit
  the whole row of the gallery; the filters' line was over the whole channel page; the corners of the segments.

- CI: the macOS Core tests no longer hold a release (a hosted macOS runner was not given for rc.9); they still run
  in the public repository and become required with an iOS head.

- Stage 4 / I4–I6 (Android): the channels on the home page with their own pages (what to take, the channel's gallery
  with "what I take" marks as the draft changes), add / remove; albums in the gallery (one tile, a tick for all of it,
  "m/n" for part of it, "Albums / Each"); "Why sign in?" on the sign-in page (closed, opens on a tap, a link to the
  code); a three-step tour after the first wallpaper.
  After the design check: a channel's settings scroll together with its gallery (they are its first row); an open album
  is a page of its own (no settings, no Save); a word nothing matches shows a banner instead of the grid; errors under
  fields are red with an icon and replace the hint; the home page's blurred background reaches under the status bar;
  the channels' header says how many pictures are still downloading. With the system's animations off, the spinners
  stand still too.

- Stage 4 / I3 (Android): the home page is a wallpaper player — the current picture with pause / play and "Don't show
  this", Back / Next thumbnails at its sides, hold for the whole screen, the count "In the mix" and "Next at", a banner
  only when something is wrong, the channels under it (their own pages come with I4). The settings (gear) are one page in
  three groups, with a theme (system / light / dark, at once) and "Check channels" every 1 / 3 / 6 / 12 hours (3 by
  default; was 6). The update check runs every 3 hours (was once a day). The word "rotation" is gone ("the mix").

- Stage 4 / I2 (engine): pause (no automatic change, also in the background, kept over a restart; the sync goes on;
  Play counts the interval from Play), a history of the last 20 pictures for "Back" ("Next" goes forward through it
  first), the rotation's count per channel and the time of the next change for the player.

- Stage 4 / I1: every channel can have its own source (mode, N, orientation, words) in the engine; the rotation is the
  union of what the channels take. Windows' "What to take" is one setting for all channels (it shows the first
  channel's, Save applies it to every channel). "Latest": 10 newest per channel by default (was 100). An rc.8 file is
  not reset: its "What to take" becomes every channel's source. A file without any channel gets the five default
  channels. "By word" takes up to 1000 matches per channel (was 1000 for all). A channel's own value that does not pass
  (N out of range, no words) is dropped on load, the channel list is kept.
- A public group is no longer taken for a channel ("channel not found"): Telegram's API shows public groups as channels
  too, and their history is people's chat.

- Android (I7, after rc.7): **What to show → Download new pictures** — "Wi-Fi only" (default) or "Any network" for the
  automatic updates; "Update" works on any network either way.
- Android (I7): a new installation asks before the first wallpaper — the picture, where to set it, **Set** or **Not now**;
  nothing changes on the phone (also in the background) until **Set**, the home page has **Set wallpaper** meanwhile.
  An update from rc.7 is not asked.

- The Laterna icon (cards flying from a phone to a screen, a 3D "L"): the app, the tray states and the Android
  adaptive and themed icons. The release check reads the APK's certificate digest in any apksigner output form.

- Renamed TWP → Laterna ("Laterna — unofficial app: wallpapers from Telegram channels"; Android package yydev.laterna):
  `Laterna.exe`, `%LocalAppData%\Laterna`, `Laterna-<version>-win-x64.zip`, "Laterna on Windows/Android" in Telegram
  → Devices, the repository `mrkaktuz/Laterna`. No data migration: TWP 0.1.0 / 0.2.0-rc do not update to Laterna;
  remove them by hand (sign out of Telegram in them first).

- Stage 2 / I8а (after the manual run of rc.2): a new installation (or a damaged settings file) starts with five
  default channels — @vizualhub, @asichakdesign, @interfacexforge, @wallpapers, @androidwalls; an existing file keeps
  its channels. A change is due exactly one interval after the last one (a 1-minute interval took ~75 s: the head now
  wakes up for it instead of waiting for its 15-second tick). The library's keep-alive requests that hit the client
  closed by a reconnect give one short WARN per reconnect instead of two warnings with stacks.

- Stage 3 / I0: the Android head — one Activity with the shared UI (a first page for now), Android 15+, test and
  release APKs (applicationId `yydev.twp`, test `yydev.twp.test` «TWP test»), versionCode from the version
  (rc.1–98, 99 = release; release tags are `vX.Y.Z[-rc.N]` only), the release APK built unsigned and signed in a
  separate CI job (arm64-v8a, release key only in the public repository's `release` environment, so no APK in
  releases until the opening), APK checks (16 KB aligned native libraries, masked API keys, the first page drawn),
  emulator smoke test on API 35/36, no Android backup of app data. The masked-keys build step moved to `src/Shared`
  for both heads.

- Stage 3 / I5: "is there a new version" on Android — once a day (at start or with the background update on Wi-Fi)
  the app asks GitHub; a newer APK is shown as a banner on the home page (Open → the release page in the browser; ×
  hides it until the next version) and a line with the release page in About. Nothing is downloaded or installed by
  the app; test builds and "Check for updates" off ask nothing.

- Stage 3 / I4: the gallery on Android — a page with three square columns, a long press to tick, the filters in a
  bottom sheet (a dot on the button and a line over the grid while one is on), Select all / Clear all / Invert in
  the "⋮" menu, the large view full screen with swipes and a full-width Select button; "Selected images" can be chosen
  on the phone now. The gallery's content is shared by the Windows window and the phone page.

- Stage 3 / I3: wallpapers in the background on Android — the system's job scheduler changes the wallpaper at the
  interval with TWP closed (from the cache, no network) and fetches new pictures every 6 h on Wi-Fi only; both survive
  a restart of the phone (a new permission: start after boot). On mobile data the open app does not fetch by itself
  either; the home page says "Waiting for Wi-Fi" after 6 h without an update, "Update" works anywhere. Large pictures
  are scaled down to about the screen's size before they are set (no out-of-memory on 6000×3990 images). The pages and
  the background share one engine and never write the session file at the same time; a process the system starts for
  a background job runs nothing of the pages. A pause asked by Telegram (FLOOD_WAIT) and the retry backoff are kept
  over a restart of the app (Windows too).

- Stage 3 / I2: sign-in by phone number on Android — number (the SIM's calling code filled in, a pasted number
  cleaned), code (where Telegram sent it, its length, "Send again" not before Telegram allows, "Paste" reads the
  clipboard only when tapped), cloud password; every error has its screen (wrong number or code, expired code, FLOOD
  countdown, no account, e-mail required, wrong password, no connection). The number, code and password are not logged
  or stored; the sign-in pages ask for no "Recents" screenshot while a number or a code is on them. A saved sign-in
  that cannot be opened now (the key store) is kept and "Try again" is offered. After the sign-in the first wallpaper
  page, as on Windows. Test APKs carry a tg://login probe button (I2.1). PRIVACY covers Android.

- Stage 3 / I1: the phone's pages — the home page (status card with "Next", "Hide", "Update" and "What to show" in
  four rows), "What to show" as a page ("Where to set": home / lock / both screens; interval 15 min – 24 h with a note
  about sleep; "Set up" as a page of its own; "Back" asks before unsaved changes are lost), About and the sign-out card;
  edge to edge with the system bars' and the keyboard's insets, the system "Back". Android services: the session and
  keys encrypted with a Keystore key, WallpaperManager with "is the wallpaper ours" by the system's wallpaper ids, no
  autostart. New installations on a phone take portrait images. The windows of Windows now host the same content
  (`SettingsView`, `AboutView`, `SignOutView`); their look is unchanged. THIRD-PARTY-NOTICES covers both heads (also in
  the APK). Sign-in by phone number comes with I2 (until then the phone shows the header of the sign-in page).

- Stage 2 / rc.4: the tray icon during a sync is the usual mark with turning arrows in a small badge at its bottom
  right (rc.3 run).

- Stage 2 / I8г: the gallery tabs show the channel's title and picture from Telegram (a picture is downloaded once per
  version into `avatars\`; a protected channel asks for none); arrows appear on the side where tabs are hidden.
  "Select all", "Clear all" and "Invert" act on the loaded images of the tab that pass the filters (one write, the
  limit of 1000, a question before clearing 10 or more). Filters by orientation (the rotation's rule) and size (Full
  HD / QHD / 4K and up) change only the view; with nothing matching the gallery loads up to 3 pages and then offers
  "Search further". The "portrait" mark on a tile follows the same rule.

- Stage 2 / I8д: "What to take" is a list with "Set up" and a summary line. "Set up" opens a card with the number
  (Latest) or the words (By word) and the orientation — Landscape, Portrait or All, each mode its own; for "Selected"
  it opens the gallery. "Desktop only" is gone: the orientations replace it (Landscape = it was on; files with
  `desktopOnly` read as Landscape, no migration). The values are a draft until Save, switching modes keeps them.
  Layout checks: controls under a modal card are not compared with it.

- Stage 2 / I8в: drop-down lists show their text in the middle of each item; number boxes have round corners under
  their focus and error frame. While TWP updates, the window's status card says "Updating…" with a spinner (at least
  a second, so a quick update does not blink; "Next" stays usable) and the tray icon turns (8 frames, 100 ms each);
  a problem (offline, signed out) shows at once. New layout checks for both, with traps.

- Stage 2 / I8б: post links are gone. "Selected images" is the images ticked in the gallery, nothing else: the links
  field in "What to show", the link field and the "selected by a link" mark in the gallery are removed. "Selected"
  with nothing ticked cannot be saved (the error is under the mode, the focus on "Gallery"). `postLinks` in an older
  `settings.json` is ignored without a warning and dropped at the next save; such a file with no ticks says "nothing
  selected" and keeps the wallpapers. No post requests to Telegram any more.

- Stage 2 / I5: self-update from GitHub Releases (no installer, no code signing). At start and at most once a day TWP
  asks the official repository (a constant; GitHub hosts only, sizes limited) for a newer release of the same kind,
  downloads `TWP-<version>-win-x64.zip`, checks its SHA-256 and installs `TWP.exe` on the next start (or from the tray
  item "Update to X and restart"); the old exe is kept as `TWP.old.exe` until then and removed after. "Update
  automatically" in Advanced (on); About shows the state. Test builds and builds without the built-in keys never
  check. CI step: version A updates itself to B from a local release folder.
  Review fixes: the new exe is copied next to the app and checked before two renames put it in place; `TWP.old.exe`
  stays (the way back) until the new version has run fine, and only one we made is removed; the license and notices
  files of the new version go along; the single-instance lock is kept until the old process ends; checks at most once
  a day even when `update.json` cannot be written, an hour after a failure; switching off cancels a running download
  and removes a downloaded version; About shows the last result after a restart; a failed install from the tray
  shows "Error"; releases without this platform's files and asset URLs outside the repository's releases are skipped;
  only the single-file `TWP.exe` replaces itself; only ASCII digits in versions.
  CI fixes: the running exe is never renamed under itself (a single-file app reads its own file while it runs; the old
  process crashed after the rename) — the downloaded exe installs itself from `update\` once the old one has ended; an
  install that cannot happen is tried at most twice per version, then given up (no loop of starts); the UI checks
  dispose the frames they save (the test process crashed with hundreds of renders).

- Stage 2 / I4: the gallery. A button next to "Selected images" opens a window with a tab per saved channel: Telegram's
  thumbnails newest first, loaded page by page while scrolling (virtualized; thumbnails kept in `thumbs\`, ≤ 200 MB),
  ticks saved at once in `selection.json` (≤ 1000) and used in "Selected images" together with the post links,
  "Selected only", a post link field that ticks a whole album, marks for linked, hidden and portrait images, and a
  zoomed view with the original (from the cache or downloaded once into it, with progress; ←/→ between images; Esc
  closes it, then the window). Banners for the mode, the limit, errors, FLOOD_WAIT (shared with the sync) and
  offline; centred states for an empty and a protected channel. "Don't show this" unticks the image; ticking a hidden
  image shows it again. "Selected" can be saved with ticks only.

- Stage 2 / I3: several channels (up to 10). Settings keep the list in `channels` next to the old `channel` (the first
  one, so 0.1.x still reads the file); a 0.1.0 file becomes a one-channel list. "Latest" takes N from each channel,
  "By word" searches all of them, selected posts may come from any channel in the list. Channels sync one after
  another; a channel that is not found or restricts saving gets its own backoff and does not stop the others (the
  stage-1 "not found" / "restricted" status only when no channel works; otherwise "Some channels are unavailable
  (n)"). The cache is filled in turns across channels; a removed channel leaves the rotation at once (its files stay
  in the cache until the limit needs the space). The window has a channel list with its state per row (checking, not
  found, restricted, no connection), "Add" with errors under the field (invalid, duplicate, over 10), × (inactive for
  the last channel), and Save blocked by a new broken channel (red stripe, footer error); a name left in the field
  counts as "Add" on Save.
  Review fixes: an unexpected error of one channel no longer stops the sync of the others (that channel backs off);
  "By word" takes its 1000 matches in turns across channels; all channels broken for different reasons show "Some
  channels are unavailable", not "@first not found"; FLOOD_WAIT during a channel check pauses further checks; "Add"
  is ignored while saving or checking; a damaged `channels` value resets only that field; the list shows the
  channel's Telegram title under its name, "No connection" with the Wi-Fi-off icon, "Checking…" text in Muted, × 20 px.

- Stage 2 / I2: hovering "Next" shows a preview of the wallpaper it will set (decided in advance, made ≤ 400 px off the
  UI thread); interval presets 30 min / 1 h / 3 h / daily plus "Custom…" from 1 minute to 24 hours (one segmented
  group); "Wallpaper position" Fill / Fit / Stretch / Tile / Center / Span as in Windows 11 (the current wallpaper is
  re-laid at once when it changes).
  Review fixes: no preview for images over 40 Mpx (PNG is decoded in full before scaling) and the tall side limited;
  any decoding failure only hides the picture; an unknown or null enum value in settings.json resets only that field
  (the file is kept); fields missing from settings.json take their defaults (they read as 0/false before); after a
  restart the next image is never the one on screen; shutdown waits for a running position change.

- Stage 2 / I1: automatic UI checks (`tests/Twp.App.UiTests`, CI artifact `ui-renders`) and the alignment fixes they
  and the design audit found: button texts centred (were 2.5–3.5 px high), radio circles on their label line,
  switches at the column's edge and grey when off, number boxes with app-style spinner buttons and right-aligned
  numbers, disabled secondary buttons keep their border, choice cards without the extra bottom padding (50 px rows)
  and their fields under the label text, "@" 6 px from the channel name, readable placeholders, "Advanced" header
  14 SemiBold on Surface, full-width language box, "x of y GB used" small and muted, the line above "Sign out" hidden
  with it, links aligned to the column edge, "Next" shows its text down to 440 px, the sign-in and About windows have
  28 px top margins, the QR fills its card (the white card is its quiet zone), the "nothing for desktops" screen has
  "Settings" too, sign-out heading closer to its text, tray status cuts channel names and words at 24 characters;
  readable placeholders at full opacity, number-box spinners and the "Advanced" line in the app's colours, "Advanced"
  header 48 px with 12 px between icon and text, buttons with 20 px side padding, QR with ≥ 4 modules of white around it.

- The status line in "What to show" wraps to two lines and shows the full text as a tooltip (a long "channel
  restricts saving" text was cut).

## 0.1.0 — 2026-11-25

First Windows release (stage 1): sign-in with a QR code, wallpapers from a public channel in the tray, "What to
show" settings, About with third-party notices, privacy policy, LICENSE (source-available) and CONTRIBUTING with a CLA.
The changes since stage 0:

- While a wallpaper is being set (a huge PNG takes Windows a few seconds) "Next" in "What to show" is inactive with a
  spinner, and "Next wallpaper" / "Don't show this" in the tray are greyed out (`WallpaperEngine.IsChanging`, also for
  scheduled changes). Before, quick clicks queued up and the wallpaper lagged behind them.

- I5 manual test fixes: the "What to show" window is never taller than 90 % of the screen's working area and is
  centred on it (with 125 % scaling its 820 px went above the screen); "Third-party libraries" joins hard-wrapped
  prose lines into paragraphs for display (the file stays verbatim; lists, indented blocks, separators and short
  lines are kept).

- I5: "About TWP" window (version, the unofficial-app notice, links to the repository, Discussions, privacy policy and
  license; "Third-party libraries" inside the same window) from the tray (also before sign-in) and Advanced.
  THIRD-PARTY-NOTICES.txt generated by tools/notices.py from the lock file (fails on copyleft/unknown licenses), built
  into the exe and shipped next to it. PRIVACY.md / PRIVACY.uk.md. Built-in API keys masked (XOR with a per-build pad,
  no AssemblyMetadata), checked in CI (`--has-builtin-keys`, no key text in the binaries).
- A QR sign-in in progress keeps its session in `session.pending.dat`; it becomes `session.dat` only when the sign-in
  succeeds. Before, quitting while the QR was shown left a never-authorized session that the next start tried
  (AUTH_KEY_UNREGISTERED). The wallpaper log line shows the post number, size and MB (`vizualhub post 77, 6000x3990,
  35.3 MB`) instead of the document id, which the log's phone-number filter hid.
- The eye button in the password field is centred vertically (icon-only "ghost" buttons centre their icon).

- "Your own API keys" hidden behind the build flag `TwpOwnKeys` (off by default): normal builds use the built-in TWP
  keys and never read keys.dat. I4 manual test fixes: the tray tooltip shows problems (nothing found, channel missing
  or protected) instead of "updated at"; Next button icon centred; radio circles in line with their labels; numbers
  centred in number boxes; equal interval segments; Enter on a segment, choice or switch saves. A keys.dat
  left by an older build is ignored (logged); a session made with those keys needs a new sign-in.
- Log: one INFO line per wallpaper change (`Wallpaper: channel/documentId (first|next|hidden|schedule)`); library warnings
  without stack frames (`[stack: N lines]`), e.g. on a network drop.
- After our own sign-out a tray click no longer replaces "You signed out" with "The session was ended in Telegram":
  that banner only appears when Telegram ended the session in use (`WallpaperEngine.SessionRevoked`); bringing the
  sign-in window to the front keeps its banner.

- CI: owner's test build `TWP-test-win-x64` with the TWP keys built in (repository secrets, pushes to main of the
  private repository only); version `0.0.1-test.<run>`; the start line of the log shows the full version and which
  key level is used.

- Core settings (level-0 defaults, validation, normalized channel/links/words), encrypted custom API keys,
  three sources (newest N / selected posts with whole albums / words in captions) + "desktop only",
  rotation without repeats per round, "Don't show this" list kept across restarts and re-posts.
  Review fixes: damaged/oversized files set aside as `*.corrupt`, invalid fields repaired one by one,
  source-generated JSON, per-file locks and retried atomic writes, keys file marker, words with `_`/`-`,
  NFC, ≤ 20 words, albums found before filters, re-posts never hide linked posts, stricter usernames.
- "What to show" window (I4) by the design: status card with thumbnail and Next, channel (checked with Telegram before
  saving: unknown/private/protected refused), three sources with their fields and errors under them, interval
  segments, Desktop only (inactive for selected posts), Start with Windows, Advanced (language applied at once,
  cache limit with used space, own API keys with validation and a new sign-in when changed, sign-out).
  Left click on the tray icon opens it after sign-in; "Settings…" in the tray. Own keys take priority over
  TWP_API_* and the built-in keys. Headless UI tests open the settings and sign-in windows on Linux.
  Review fixes: all field errors at once; own keys and autostart are saved before the window closes (errors shown
  in the footer); channel check ≤ 15 s and cancellable; unreadable own keys never silently fall back to built-in
  ones: the sign-in window shows "Couldn't read your API keys" with "Try again" / "Forget my keys and sign in again"
  and never starts a QR by itself (the session is kept); own keys are saved last; a sign-in in progress stops when the keys change; windows never block a shutdown;
  autostart honours Windows' "disabled" switch and replaces entries of a moved exe; cache size measured off the UI
  thread; language change updates the tray texts without re-creating the icon; stable headless spinner test.
- Windows app (I3): sign-in window by the design (QR with expiry bar and seamless refresh, cloud password with wrong /
  flood states, offline with countdown and auto-retry, login error with retry, first wallpaper with preview, "nothing
  for desktop"), tray with state icons for light/dark taskbars and the menu of the design, sign-out with confirmation,
  "Signing out…" and results; OS network events → engine; UI strings generated from the design (en/uk, plural forms),
  Inter font, design tokens for light/dark. The stage-0 spike window is gone.
  Review fixes: password kept while checked and selected when wrong, "Back to QR" restarts cleanly, the window
  reopens on QR after sign-out/revocation, Fluent accent = terracotta (no system blue), button/field states,
  spinners, error border, footers per screen, flood before the password shown as a login error; an unreadable
  session (other keys/user) leads to a fresh sign-in; preview decoded off the UI thread; "Quit" cleans up first;
  no sign-in during a running sign-out; "online" = an adapter with a default gateway (virtual adapters ignored);
  unexpected UI exceptions are logged; all UI texts (technical ones too) come from docs/design/strings.js.
  Hotfix after the first Windows CI run: the spinner animated RenderTransform, which has no animator in Avalonia 12
  ("No animator registered…") and stopped the app at start → RotateTransform.Angle; headless UI smoke tests on Linux
  now open windows with the app styles, so such errors fail before Windows.
- Manual test I3 (Windows 11 26H2): black desktop after the first wallpaper when the same file path had been the
  wallpaper before (cache cleared and downloaded again) — Windows does not re-read an unchanged path; the setter now
  resets the wallpaper first in that case.
- Manual test I3: after a sign-out offline the "end it in Devices" banner appeared only once the network was back;
  it is now shown on the "No connection" screen too.
- Manual test I3: a session ended from the phone was noticed only at the next sync (6 h) → a light session check
  every 10 min; an abandoned request failing later was logged as ERROR ("Unobserved task exception") → such
  failures are observed, and network ones are WARN. Also: every abandoned request is observed (incl. after dispose), offline login retries log
  once per outage, routine "server salt changed" is not logged, the no-keys screen has no "read-only access" line.
- Manual test I3 (2FA on the owner's account): the library logged the cloud password HINT → removed from the log;
  the old "signed out" banner stayed after "Back to QR code" → cleared when a new sign-in starts.
- With a single image in the rotation the wallpaper is not re-set while it is really on screen (no flicker; a
  wallpaper replaced by the user or another app is put back at the next change). The Windows setter resets the
  wallpaper only for a file changed since it set it in this process.
- Repeat of the I3 manual test: the library's own reconnect warnings were written on every retry while offline → the
  same library message is logged at most once per 5 min; the "waiting for QR login" line (every 30 s) is not logged.
- **I3 manual test passed 24.11.2026** (Windows 11 Pro 26H2, 1 monitor; test account + 2FA scenario on a second account):
  all steps ok after the fixes above, repeated on build b892a3d. Skipped by the owner: UI language switch (13).
- CI: the Windows smoke test always prints the app log and fails only on real " ERROR " lines.
- Engine (Core): incremental sync (newer pages without gaps, older on demand, selected posts by id), downloads
  newest first with the first file shown at once, cache limit with safe eviction, schedule that survives restarts
  and sleep (one change), statuses with priority, offline/online handling, FLOOD_WAIT pause, retries, WARN vs ERROR.
  Telegram source: scanned range in results, revoked session as NotAuthorizedException, MarkConnectionStale.
  Review fixes: resumable scan gaps, cache keeps only the newest images that fit (no re-downloads), future times
  count as overdue, one change for parallel ticks, write failures reported not thrown, new channel shown at once,
  "nothing found" status, backoff, sync restart on settings change, offline cancels sync, network debounce,
  link-safe temp files and cache folder check, validated thread-safe index, connection errors as a Core type.
  Second round: bad/protected channel follows the backoff (no resolve on every tick, negative cache), channel id in
  the index, sync on sign-in, interrupted-by-offline sync finished, all Telegram API errors as Core types,
  "nothing fits" reported, final eviction uses the current limit, a short history page is not the channel start.

## 0.0.1 — 24.11.2026 (stage 0, not released)

- Project started: plan, design handoff (`docs/design/`).
- Core: desktop/phone classification by aspect ratio + caption hints, post link parser, image header reader,
  album captions, DPAPI-ready encrypted session store, redacting log.
- Telegram: QR login with 2FA, channel history, original document download (FILE_REFERENCE refresh, ≤ 2 parallel).
- Windows spike app: QR login, download 3 latest desktop originals, set wallpaper (Fill), tray, en/uk.
- Content protection respected: channels/posts with "restrict saving content" are never downloaded.
- Name: TWP, subtitle "unofficial wallpaper app for Telegram channels" (Telegram API Terms 2.3).
- Review fixes (stage 0): sign-out deletes the local session even offline (15 s server timeout);
  cache file extension only from MIME type; files over 100 MB are skipped, `.part` removed on error;
  PNG/BMP/JPEG header edge cases; classifier: apostrophes, plurals, no "комп" false hits;
  links: case-insensitive host, ≤ 50 links, id limit; log masks profile path and hex keys;
  session written with WriteThrough, no writes after close; sign-out never throws (reports a locked file);
  `.part` leftovers removed at start; Telegram errors are library-neutral (Core); locked restores with one RID set for test and publish.
- Spike test on Windows 11 26H2 (owner): offline error showed the raw transport message → network errors are now
  recognised through wrapped exceptions (IOException → SocketException) and shown as "No connection".
- Same test: after Wi-Fi came back, "Looking for wallpapers…" hung on the dead connection → every Telegram call
  has a timeout (30 s; downloads: 60 s without progress), and after a network failure the connection is reset
  before the next call (only after network failures/timeouts, not after server answers like "channel not found").
  QR login also starts on a fresh connection. QR login links are no longer written to the log.
- Same test: offline sign-out message was overwritten by the automatic new login ("No connection") and a dead QR
  stayed on screen → the sign-out result is a separate line; a failed or cancelled login hides the QR, closes the client and shows "Try again".
- **Stage 0 gate passed 24.11.2026:** manual spike on Windows 11 Pro 26H2 (build 26300), 1 monitor — QR + 2FA,
  originals 2560×1596, wallpaper, tray, single instance, restart, sign-out online/offline, session terminated from
  the phone, build without keys, offline/online recovery, log without tokens/keys. Deferred to the first public
  release: content-protected channel (14), language switch (11), clean Windows Sandbox (19), several monitors.
- CI: Core + Telegram-mapping tests on Linux/Windows/macOS, Windows tests + smoke start on Server 2022/2025;
  release only from tags via the protected `release` environment, provenance attestation, draft release.

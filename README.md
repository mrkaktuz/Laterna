# Laterna — unofficial app: wallpapers from Telegram channels

> Laterna is an unofficial app and is not affiliated with, endorsed or sponsored by Telegram. "Telegram" is a trademark of
> its owner. Laterna uses the Telegram API and works with your own Telegram account. · [Українською](README.uk.md)

Laterna picks up wallpapers from public Telegram channels (a new installation starts with a few, see below; you can change the list)
and changes your desktop wallpaper on a schedule. It downloads the **original files** the channels post,
not the compressed previews.

**Version 0.1.0** — the first Windows release. What changed: [docs/HISTORY.md](docs/HISTORY.md).

| Platform | Status |
|---|---|
| Windows 11 / 10 (22H2), x64 | 0.1.0 (checked by hand on Windows 11; Windows 10 only in CI) |
| Android 13+ | beta |
| iOS (two latest versions) | research (iOS does not let apps set wallpapers directly) |

## How it works

- You sign in with your own Telegram account by scanning a QR code (Telegram → Settings → Devices → Link Desktop Device).
- Laterna only **reads** public channels (not groups). It doesn’t post, join channels or read your chats.
- The session is stored only on your computer, encrypted for your Windows user (DPAPI).
- Channels that restrict saving content are respected: Laterna does not download from them.
- Images are kept in a local cache. Nothing is uploaded anywhere; there is no Laterna server.

## Settings ("What to show")

Left click on the tray icon opens the window. Everything has a default; change only what you need:

- **Channels** — up to 10 public channels (`name`, `@name` or `t.me/name`; **Add**, × removes one; at least one
  stays). A new channel that is unknown, private or "restricts saving content" is marked in the list and blocks Save
  until it is removed (checked when online and signed in; otherwise when you save, or the status tells after the
  sync). A channel that breaks later does not stop the others: it is skipped and retried later, and the tray status
  says how many are unavailable.
- **What to take** — one setting for all the channels in the list (saving it applies it to every channel), a list
  with **Set up** next to it and a summary line under it: *Latest from the channels* (Set
  up: the newest N images **from each channel**, 10–1000, 10 by default, and the orientation), *Selected images* (Set up opens the
  **Gallery**: the images you tick there; it cannot be saved with nothing ticked) or *By a word in the caption* (Set
  up: the words and the orientation; searches every channel in the list; several words separated by commas;
  `#hashtags` work; if nothing matches, the previous wallpapers stay). **Orientation**: *Landscape* (for a monitor,
  the default on Windows), *Portrait* (for a phone; with Fill a monitor cuts its edges) or *All*; selected images are
  taken as ticked. The values are kept per mode and saved with **Save**. With several channels the wallpapers are
  mixed, and the cache limit is shared between them evenly (in turns, newest first).
- **Gallery** (Set up in *Selected images*; a tab per saved channel with its title and picture from Telegram; arrows
  when the tabs do not fit) — the channel's images as Telegram's small previews, newest first, more while you scroll.
  A tick is saved at once (up to 1000) and is used in *Selected images* mode; ticking an image you hid with "Don't
  show this" shows it again, and "Don't show this" unticks it. **Select all**, **Clear all** and **Invert** work on the
  images of this tab that are loaded and pass the filters (never on hidden ones; up to the limit of 1000; clearing 10
  or more asks first). **Filters** — orientation (All / Landscape / Portrait, the same rule as in What to take) and size
  (Full HD, QHD or 4K and up) — change only what is shown, not the ticks; when nothing loaded matches, the gallery
  loads up to 3 more pages and then offers *Search further*. A click opens the image large: the original comes from
  the cache or is downloaded once into it. **On Android** the gallery is a page: three square columns; a tap opens the
  image, a tap on the circle or a long press ticks it; the filters are behind the filter button at the top (a dot
  shows when one is on, and a line above the grid says which, with *Reset filters*); Select all / Clear all / Invert
  are in the **⋮** menu; in the large view swipe left or right for the next one; the system Back closes the view,
  then the gallery.
- **Change every** — 30 min, 1 hour, 3 hours, daily, or *Custom…* from 1 minute to 24 hours.
- **Wallpaper position** — Fill, Fit, Stretch, Tile, Center or Span (across monitors), as in Windows; changing it
  re-lays the current wallpaper at once.
- Hovering over **Next** shows a preview of the wallpaper it will set.
- **Start with Windows**.
- **Advanced** — language (system / Українська / English), **Update automatically** (on; see "Updates"), cache limit (1–50 GB, the oldest files no longer
  needed are removed first), the cache folder, sign out.

Tray menu: Update to X and restart (only when an update is downloaded), Next wallpaper, Don't show this one, Refresh now, Open folder, Settings…, Sign out of Telegram…, Quit.

## Install and first start

1. Download `Laterna-<version>-win-x64.zip` from [GitHub Releases](../../releases) (official builds are published there
   only) and check it against the `.sha256` file next to it (PowerShell: `Get-FileHash Laterna-*.zip`).
2. Unpack it anywhere (for example `%LocalAppData%\Programs\Laterna`) and start `Laterna.exe`. No installer, no .NET needed.
   Builds are not code-signed yet, so Windows SmartScreen warns on the first start: **More info → Run anyway**.
3. Scan the QR code with Telegram on your phone (Settings → Devices → Link Desktop Device); enter your cloud password
   if you have one. The first wallpaper appears within a couple of minutes; Laterna then lives in the tray.
4. Left click on the tray icon opens the settings. To remove Laterna: turn off "Start with Windows", then Advanced → Sign
   out of Telegram, quit it and delete the folder with `Laterna.exe` and `%LocalAppData%\Laterna`.

Limits of 0.2.0: Windows only; channels that restrict saving content are skipped.

## Android (in development, stage 3)

Laterna for Android 13+ is in beta: the APK is in the releases (pre-releases).

- **First start:** enter your phone number with the country code (the code of your SIM's country is filled in). Telegram
  sends a sign-in code — usually to the Telegram app on your phone or computer, sometimes by SMS or e-mail (Telegram
  decides; it may not send SMS to apps other than its own). Enter the code, then your cloud password if you have one.
  Laterna does not register Telegram accounts: create one in the Telegram app first. The number is sent only to Telegram and
  is not stored. Telegram may ask on one of your other devices whether this sign-in was you — confirm it, or Telegram
  ends Laterna's session. From 0.3.1 Laterna then looks through the channels, and a short tour leads you through the
  app with your own taps: add a channel, make two mixes, put one on the home screen and the other on the lock screen.
  Nothing on the phone changes before you set a screen up. The tour can be skipped and taken again from the settings.
  From 0.3.3 the first load takes the first 25 pictures of every channel (the smaller ones first) (on any network, mobile data too —
  often a few hundred MB, sometimes over 1 GB, so connect to Wi-Fi first if your data is limited; it shows the progress), and the tour starts when they are here; skipping the tour of a new install
  still adds @vizualhub (nothing changes in your Telegram account).
- **Three tabs** at the bottom (0.3.x): **Wallpapers**, **Mixes**, **Channels**; coming back to a tab shows its list
  (0.3.2).
- **Wallpapers:** the home screen and the lock screen side by side — what is on each now, the mix and how often, the
  next three pictures, **Back** / **Pause** / **Next**, and **Set up** / **Change**: one to five mixes taking turns
  (random or newest first) every 15 minutes to 24 hours, one picture, the lock screen like the home one, or off. A card
  says "Not from Laterna" when another app set that screen. Android changes the wallpaper in the background even with
  Laterna closed (a few minutes early or, while the phone sleeps, later; after a long sleep one change, not all the
  missed ones).
- **Mixes:** up to 20 of your own; a new install has none — you make them in the tour or with **New mix**: **Newest**
  (N from each channel, with an orientation and colours, per channel "skip" or own values), **By word** (words or
  #tags in the captions; the most frequent ones of the channels are offered under the field) or **Pick** (pictures you
  tick in the channels' galleries). Each mix has its own way of placing (**Fill** — the middle, cropped; **Fit** — all of
  it over a blurred copy; **Stretch**). A mix's page filters by colour and orientation; tapping a picture opens a view
  that looks only (nothing changes on the screens) until **Set…**; **To mix**, **Save**, **More** (remove from the mix,
  don't show again).
- **Channels:** every channel with "N pictures in M mixes"; Laterna reads each channel's posts up to its 500 newest
  pictures (at most one request every 1.5 s) and, from 0.3.2, downloads them ahead: a channel can be used in mixes once
  its first 25 are here ("Preparing the first pictures: N of 25"), the rest come in the background under the network
  rule (a banner at the top shows the progress; × hides it until the download ends). Older pictures beyond 500 leave
  the phone, except the ones you picked by hand or that are on a screen. A channel's page filters the whole channel by
  **Colour**, **Orientation** and **Albums / Each**; older pages come from Telegram below a line. A tap
  on a picture opens its menu (view, Set…, to a mix, save, hide); a long press chooses several to add to mixes at once.
  **Add channel** at the end of the list; **Delete** is in a channel's ⋮ (not the only channel).
- **How it works on a phone:** large pictures are scaled down to about the screen's size first.
  The channels are checked every 3 hours by default (**Settings → Check channels**: 1, 3, 6 or 12 hours). New pictures
  are fetched automatically only on Wi-Fi that Android does not mark as metered (a phone's hotspot counts
  as mobile data) — the Wallpapers tab says "Waiting for Wi-Fi" when that has held them back for longer than that; **Update**
  works on any network. **Settings → Download new pictures → Any network** lets the automatic updates use mobile
  data too (one picture can be up to 35 MB). After **Sign out of Telegram** the wallpaper keeps changing from the pictures already there. The changes continue after a restart
  of the phone. **Force stop** in Android's app settings stops them until you open Laterna again. Some phone makers save
  battery aggressively and may delay or stop background work: if the wallpaper stops changing, allow Laterna to run in the
  background (Settings → Apps → Laterna → Battery → "Unrestricted" or similar; the name differs by maker). The lock screen
  of some vendor shells (carousels, own lock screens) may ignore pictures from other apps.
- **Install and update:** download `Laterna-<version>-android.apk` from [GitHub Releases](../../releases) on the phone
  (while the repository is private you must be signed in to GitHub). Android asks to allow the app you open the APK from (usually your
  browser) to *install unknown apps* once; Play Protect may warn about an app it does not know — that is expected for apps outside Google
  Play. If you want, check the file against the `.sha256` next to it. An update is the newer APK installed over the
  old one (your settings and sign-in stay); Android installs it only if it is signed with the same key as the installed
  app. Every 3 hours Laterna asks GitHub whether there is a new version (only in release builds and once the repository
  is public; test builds ask nothing). From 0.3.0, when one is available, **Update** on the Wallpapers tab downloads the
  APK from the release, checks its SHA-256 (a check against a damaged download, not a signature) and opens Android's
  installer. The first time Android asks you to allow Laterna to *install unknown apps* (you can turn it off later in
  Android settings); Android installs only an update signed with the same key. Updates come from your channel: stable,
  beta or dev (Diagnostics). Turn checking off in **Settings → Check for updates**.
- **Notifications** (0.3.1): «New wallpapers» after the channels bring new posts and «New versions» — local, with no
  server. Laterna asks for the permission only from its card or a switch in the settings; turn them off there or in
  Android's settings. While pictures download in the background (0.3.5), a quiet ongoing notification shows the
  progress — this is how Android lets the download go on when Laterna is not on the screen.
- **Background work** (0.3.6): Android holds back background work of an app that is not opened for a while — the
  wallpapers then change late. Laterna also sets an alarm Android lets go off in deep sleep. If the wallpapers still
  change late: **Settings → Background work → No battery limits** (Android's own dialog), or **Keep running** (off by
  default) — Laterna stays active with a quiet notification and changes the wallpaper on time and right after an unlock.
- **Pictures on the phone** (0.3.1): a big picture is kept as a copy scaled to your screen (nothing your screen can show is
  lost; 0.3.2: JPEG at quality 95, PNG stays PNG), so the cache holds more — up to 10 channels × 500 pictures, roughly
  5–10 GB; the cache limit is 10 GB on a new install (0.3.2; an existing one keeps its own) and the downloads always
  leave 1 GB free on the phone; **Save** downloads the original again (up to about 35 MB over your current network).
  **Settings → Storage** shows the pictures and the index and has **Clear cache** (the pictures on the screens and the
  next ones stay). **Settings → Take the tour again**; the hidden Diagnostics has **Start from scratch** (like a new
  install, you stay signed in).
- **Tablets** (0.4.0, in development): a tablet (the screen's shorter side at least 600 dp) turns with the system, a phone
  stays upright. Android keeps one wallpaper picture and shows it right only in the position it was set in: Laterna
  makes it for the tablet's position at that moment (the middle of the picture, no bars); after a turn the other
  position shows it zoomed in or from its left edge until the next change. A copy of a big picture covers a square of
  the screen's longer side, so it serves both positions (the cache fills faster than on a phone). What is made new on a
  tablet — a channel, a mix's rule, a new installation's set — takes **landscape** pictures (a phone: portrait); what
  you already have keeps its own. The tour on a tablet asks for landscape: a mix with «Landscape», and three landscape
  pictures from any channel.
- **Before uninstalling**, use **Settings → Sign out of Telegram**: uninstalling (or clearing the app's
  storage) does not end the session in Telegram; otherwise end it in Telegram → Settings → Devices ("Laterna on Android").

## Updates

Laterna updates itself from [GitHub Releases](../../releases): every 3 hours (at start or later while it runs; after a failed check, again an hour later) it asks GitHub whether
there is a newer version, downloads it in the background, checks it against the SHA-256 published with the release (this catches a damaged download, but is not a signature: Laterna trusts what is published in the official repository's releases)
and installs it on the next start (or at once from the tray: **Update to X and restart**). It replaces `Laterna.exe`, `LICENSE.txt` and `THIRD-PARTY-NOTICES.txt` in
its folder, so the folder must be writable (`%LocalAppData%\Programs\Laterna` is). Turn it off in **Advanced → Update
automatically**; then Laterna never contacts GitHub. A stable version only takes stable releases; a pre-release (`-rc`)
also takes newer pre-releases. Test builds do not update. The new `Laterna.exe` is not code-signed either, so if you start
it by hand SmartScreen may ask again. The previous version stays next to it as `Laterna.old.exe` until the new one has
started fine; if the new version ever does not start, quit Laterna and rename `Laterna.old.exe` back to `Laterna.exe` (and turn off **Update automatically**, or it will update again).

## Your Telegram account

Telegram monitors accounts that sign in through unofficial apps. Laterna only reads public channels, downloads only a few files at a time
and respects Telegram's rate limits, but we cannot guarantee that Telegram will never limit your
account. Use at your own risk.

## Content and copyright

Laterna does not host, provide or re-upload any images. It downloads files from a Telegram channel you choose, to your own
device, the same way you could save them in Telegram yourself; on Android it only scales them down to your screen and
does not alter them otherwise. Images belong to their authors. Use them only as
personal, non-commercial wallpapers and respect the authors' and channel's terms. You are responsible for the channels
you choose. Channels and posts protected from saving are skipped.

**Save** puts a copy of the original into your phone's Photos (Pictures/Laterna). It is your personal copy: the image
still belongs to its author — do not publish or share it without the author's permission. The copy stays after Laterna
is uninstalled.

The default channels of a new installation — [@wallpapers](https://t.me/wallpapers), [@androidwalls](https://t.me/androidwalls) (on Android the tour then offers [@asichakdesign](https://t.me/asichakdesign) and [@interfacexforge](https://t.me/interfacexforge)), and on Android [@vizualhub](https://t.me/vizualhub), which the first-run tour has you add (or which is added if you skip the tour) — are third-party channels not affiliated with Laterna; Laterna only suggests them as a start, and you can remove any of them.

## Privacy

Laterna has no server and sends the developer nothing; it talks to Telegram and, for updates, to GitHub (can be turned off). See the [Privacy Policy](PRIVACY.md).

## Feedback

Bug reports and ideas: [GitHub Discussions](../../discussions).

## License

**Source-available, not open source.** You may use and freely share unmodified official builds from
[Releases](../../releases). You may fork this repository only to prepare a pull request. Building and distributing
your own builds, or publishing the app in app stores, is not permitted. See [LICENSE](LICENSE) and
[CONTRIBUTING](CONTRIBUTING.md). Third-party components: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) (also in
the release zip and in the app: About → Third-party libraries).

Code structure and CI: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

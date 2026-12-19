# Laterna — unofficial app: wallpapers from Telegram channels

> Laterna is an unofficial app and is not affiliated with, endorsed or sponsored by Telegram. "Telegram" is a trademark of
> its owner. Laterna uses the Telegram API and works with your own Telegram account. · [Українською](README.uk.md)

Laterna picks up wallpapers from public Telegram channels (a new installation starts with a few, see below; you can change the list)
and changes your desktop wallpaper on a schedule. It downloads the **original files** the channels post,
not the compressed previews. A channel that posts only photos (not files) can be taken too: **Take compressed photos**
in the channel's ⋮ menu — Laterna turns it on by itself for a channel whose newest posts have no files, and marks such
pictures "compressed"; a photo beside the file of the same picture is never taken.

**Android and Windows: beta.** Builds and what changed: [Releases](../../releases).

| Platform | Status |
|---|---|
| Windows 11 / 10 (22H2), x64 | beta (checked by hand on Windows 11; Windows 10 only in CI) |
| Android 13+ | beta |

## How it works

- You sign in with your own Telegram account by scanning a QR code (Telegram → Settings → Devices → Link Desktop Device).
- Laterna **reads** public channels (not groups) and, under a post that has only a compressed photo, its comments — to take
  the original the channel or an admin of its discussion group posted there (for that it may look at the group's list
  of admins; it is kept only in memory, for up to an hour). It doesn’t post, join channels or groups,
  mark anything as read or read your chats — in Saved Messages it only looks for its own backups.
- It writes only to your **Saved Messages**: backups of your channels and mixes, when you make one or turn automatic
  backups on (`#laterna_backup`; it deletes only its own older backups, keeping up to 10 per device). Saved Messages is a Telegram cloud chat, not
  end-to-end encrypted; the backups stay there after you remove Laterna (search for `#laterna_backup` to delete
  them).
- The session is stored only on your computer, encrypted for your Windows user (DPAPI).
- Channels that restrict saving content are respected: Laterna does not download from them.
- Images are kept in a local cache. Apart from the backups in your Saved Messages, nothing is uploaded
  anywhere; there is no Laterna server.
- A mix can be shared as a link (`laterna://mix/…`) or a QR code: the mix’s name, the channels’ @names, the post
  numbers and, for a mix with a rule, the rule (its words, colours and the channels' settings in the mix) — not a
  secret, and nothing about you, your device or your account. To import one: **Mixes → New mix → Import → Paste**
  (the clipboard is read only when you tap **Paste**).

## Install and first start

1. Download `Laterna-<version>-win-x64.zip` from [GitHub Releases](../../releases) (official builds are published there
   only) and check it against the `.sha256` file next to it (PowerShell: `Get-FileHash Laterna-*.zip`).
2. Unpack it anywhere (for example `%LocalAppData%\Programs\Laterna`) and start `Laterna.exe`. No installer, no .NET needed.
   Builds are not code-signed yet, so Windows SmartScreen warns on the first start: **More info → Run anyway**.
3. Scan the QR code with Telegram on your phone (Settings → Devices → Link Desktop Device); enter your cloud password
   if you have one. Laterna downloads the first pictures of the channels (a new installation starts with @vizualhub)
   and then offers to put «New from channels» on the desktop every hour: **Yes, set it** — or **Later** and set the
   screens up yourself in **Wallpaper → Change** (until then nothing is changed on your computer).
4. Left click on the tray icon opens the window (it keeps its size, place and «maximized» between starts).
   A backup comes back in **Settings → Backups → Restore from a backup** (on this or another device: add to what is
   there, or replace everything). To remove Laterna: turn off "Start with Windows" and the desktop menu
   item and sign out of Telegram in the settings, close Laterna from the tray and delete the folder with `Laterna.exe`,
   `%LocalAppData%\Laterna` and, if you moved the cache, `Laterna cache` in the folder you chose, and the key
   `HKEY_CURRENT_USER\Software\Classes\laterna`. Backups in Saved Messages stay in your Telegram account. Windows keeps its own copies of your wallpapers: choose others in Windows Settings →
   Personalization.

Limits: channels that restrict saving content are skipped.

## Windows (beta)

The Windows version works like the phone app: mixes and two screens, **Desktop** and **Lock screen**.

- **The window.** Left click on the tray icon (or starting Laterna again) opens it: **Channels · Wallpaper · Mixes** on
  a rail on the left (Ctrl+1/2/3), the settings under the gear (Ctrl+,). Closing the window (×) keeps Laterna in the
  tray; **Close** in the tray menu quits it. Started by Windows at sign-in, Laterna stays in the tray.
- **Wallpaper.** A card for each screen: what it shows now, its mix, how often, the next three pictures and
  Back · Pause · Next. **Change** sets a screen up: one or more mixes in turn (every 15 min – 24 h), one picture, or off
  (the lock screen also **Same as desktop**). One picture goes on every monitor. After a sleep the picture changes once.
- **The desktop background.** If Windows shows a slideshow, "Windows spotlight" or a solid colour on the desktop,
  Laterna switches the background to "Picture" when it sets one, and the desktop card says so (with a button to Windows'
  settings). If you choose another mode in Windows afterwards, Laterna respects it on its schedule; **Next**, **Back** or
  the desktop's menu item switch back to "Picture". The desktop's right-click menu has **Laterna: next wallpaper**
  (on Windows 11 in the full menu: Shift + right-click, or Shift+F10; Windows 11's new menu shows only packaged apps'
  items); a switch in Settings removes it (the key
  `HKEY_CURRENT_USER\Software\Classes\DesktopBackground\Shell\Laterna.Next`) — turn it off before deleting Laterna.
- **How to fit** (a mix's setting, and **Set as wallpaper**): Fill, Fit, Stretch, Tile, Center, with a preview at your
  main monitor's proportions; the way is applied on **Done** (**Cancel** or Esc keeps the old one).
- **Channels and mixes with a mouse.** A click on a picture opens its view — the picture as large as the window allows,
  the actions in a bar at the bottom (←/→ go through, Esc closes); the right
  button opens its menu (view, set as wallpaper, add to a mix, save as…, don't show; in a mix also remove, or Delete);
  Ctrl+click chooses several, Shift+click a range, then **Add to mix…**. **Save as…** asks where and saves the original
  from Telegram (not for channels that restrict saving).
- **The tray menu** drives the desktop: Next, Previous, Pause / Resume, Don't show this one, Refresh channels, Open
  Laterna, Close.
- **Channels.** A channel's tiles show a blurred preview of each picture at once (also offline) and the thumbnail fades
  in over it — no grey squares; what is on screen goes to Telegram first. A channel with nothing to show says why (only
  compressed photos — with the offer to take them — or no pictures at all); the page of a channel read for the first
  time says "Reading @channel…" instead of grey tiles ("Reading the channel…" in the list). A picture opens on the whole screen at once, its original coming in it. Under a filter the end of a channel says
  "M of N". `@username` on a channel's page opens the channel in Telegram (straight in Telegram Desktop when it is
  installed). An open album has its way back to the
  channel's posts (←, Esc, the mouse's back button). Banners, separators and other pictures that are not wallpapers
  (very long or tiny ones) are not shown or downloaded. When Telegram asks to wait, the page counts the seconds down and
  carries on by itself (it is not an error).
- **Settings:** how often channels are checked, the cache limit and the disk space, **the cache folder** (**Move…** puts
  the downloaded pictures on another drive: copied, checked, then the old folder is deleted; the wallpapers keep changing
  meanwhile; if that drive is unplugged, Laterna says so and offers the default folder again), language, theme, start
  with Windows and automatic updates (both apply at once and say so), About, sign out.
- **The tray icon** is the coloured "L"; a small mark shows syncing, a pause, an update ready, offline or a problem.

### Lock screen

- Laterna can change the Windows lock screen picture too: a mix of its own, one picture, or **Same as desktop**. Out
  of the box it is off — Laterna does not touch the lock screen until you set it up.
- When you set the lock screen up in Laterna (or press **Next** on its card), Windows switches it from "Windows
  spotlight" to "Picture" by itself. A slideshow is not switched off: while it is on, Windows does not show Laterna's
  picture — the card says so and opens Windows' lock screen settings.
- If you choose "Windows spotlight" or a slideshow again in Windows afterwards, Laterna respects it and stops changing
  the lock screen until you choose "Picture" or press **Next**.
- On a computer managed by an organisation a policy may forbid changing the lock screen: Laterna then leaves it alone
  (and never puts those pictures on the desktop instead).
- Laterna manages only the lock screen's picture. Its card has a link to Windows' lock screen settings for the rest.
- If Windows refuses a picture, Laterna tries again at the next interval; the desktop goes on changing. Right after a
  sleep Windows may time out on the lock screen: Laterna tries once more 30 s later.
- Turned off, the lock screen keeps the last picture Laterna set. To get your own back: Windows Settings →
  Personalization → Lock screen.

## Android

Laterna for Android 13+ is in beta: the APK comes with the releases that include Android.

- **First start:** enter your phone number with the country code (the code of your SIM's country is filled in). Telegram
  sends a sign-in code — usually to the Telegram app on your phone or computer, sometimes by SMS or e-mail (Telegram
  decides; it may not send SMS to apps other than its own). Enter the code, then your cloud password if you have one.
  Laterna does not register Telegram accounts: create one in the Telegram app first. The number is sent only to Telegram and
  is not stored. Telegram may ask on one of your other devices whether this sign-in was you — confirm it, or Telegram
  ends Laterna's session. Laterna then looks through the channels, and a short tour leads you through the
  app with your own taps: add a channel, make two mixes, put one on the home screen and the other on the lock screen.
  Nothing on the phone changes before you set a screen up. The tour can be skipped and taken again from the settings.
  The first load takes the first 25 pictures of every channel (the smaller ones first) (on any network, mobile data too —
  often a few hundred MB, sometimes over 1 GB, so connect to Wi-Fi first if your data is limited; it shows the progress), and the tour starts when they are here; skipping the tour of a new install
  still adds @vizualhub (nothing changes in your Telegram account).
- **Three tabs** at the bottom: **Wallpapers**, **Mixes**, **Channels**; coming back to a tab shows its list.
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
- **Channels:** every channel with "N pictures in M mixes"; Laterna reads each channel's posts up to its 3000 newest
  pictures (at most one request every 2 s) and downloads 100 of each channel ahead — what the screens' mixes want of it
  first, then its newest; the rest come when you open or pick them. A channel counts in mixes from its
  first downloaded picture and the mixes fill as the rest come (the first 25 of each come on any network — "Preparing the
  first pictures: N of 25" — the rest in the background under the network rule; the status line at the top of every tab
  shows what Laterna is doing). Pictures older than the channel's 3000 newest leave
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
  Android asks to allow the app you open the APK from (usually your
  browser) to *install unknown apps* once; Play Protect may warn about an app it does not know — that is expected for apps outside Google
  Play. If you want, check the file against the `.sha256` next to it. An update is the newer APK installed over the
  old one (your settings and sign-in stay); Android installs it only if it is signed with the same key as the installed
  app. Every 3 hours Laterna asks GitHub whether there is a new version (only in release builds; test builds ask
  nothing). When one is available, **Update** on the Wallpapers tab downloads the
  APK from the release, checks its SHA-256 (a check against a damaged download, not a signature) and opens Android's
  installer. The first time Android asks you to allow Laterna to *install unknown apps* (you can turn it off later in
  Android settings); Android installs only an update signed with the same key. Updates come from your channel: stable,
  beta or dev (Diagnostics). Turn checking off in **Settings → Check for updates**.
- **Notifications**: «New wallpapers» after the channels bring new posts and «New versions» — local, with no
  server. Laterna asks for the permission only from its card, a switch in the settings or **Show this in the
  notification shade too** under the status line; turn them off there or in Android's settings. While Laterna works in
  the background (updates the channels, downloads pictures, makes a backup), a quiet ongoing notification shows what it
  is doing — this is how Android lets the work go on when Laterna is not on the screen.
- **Background work**: Android holds back background work of an app that is not opened for a while — the
  wallpapers then change late. Laterna also sets an alarm Android lets go off in deep sleep. If the wallpapers still
  change late: **Settings → Background work → No battery limits** (Android's own dialog), or **Keep running** (off by
  default) — Laterna stays active with a quiet notification and changes the wallpaper on time and right after an unlock.
- **Pictures on the phone**: a big picture is kept as a copy scaled to your screen (nothing your screen can show is
  lost; JPEG at quality 95, PNG stays PNG), so the cache holds more — 10 channels × 100 pictures ahead are roughly
  1–2 GB; the cache limit is 10 GB on a new install (an existing one keeps its own) and the downloads always
  leave 1 GB free on the phone; **Save** downloads the original again (up to about 35 MB over your current network).
  **Settings → Storage** shows the pictures and the index and has **Clear cache** (the pictures on the screens and the
  next ones stay; a sheet shows the progress, downloads wait meanwhile). Removing a channel asks **Keep in cache** (its
  files wait, its pictures come back if you add it again) or **Remove everywhere** (its files, its pictures in every
  mix and in «Don't show» go; your backups are not touched). **Settings → Take the tour again**; the hidden Diagnostics has **Start from scratch** (like a new
  install, you stay signed in).
- **Tablets** (in development): a tablet (the screen's shorter side at least 600 dp) turns with the system, a phone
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
automatically**; then Laterna never contacts GitHub. 0.4 updates by channel, as the phone app: a stable version takes
stable releases, a beta version (`-beta`) beta and stable ones, a dev version (`-dev`) any newer one; the channel is
the one of the version you installed and stays after an update. A release without the Windows zip is skipped. Test
builds do not update. **From 0.2.0-rc.x:** rc.12/rc.13 take the 0.4 version by themselves; the new version keeps your
settings (channels, interval, cache limit, language, theme, channel checks, updates), start with Windows and the Telegram sign-in, and starts otherwise as a new
installation — the pictures ticked in rc.x do not become a mix (the old files are not deleted). An rc.x updated this way stays on the dev channel (its first 0.4 version is a -dev). The new `Laterna.exe` is not code-signed either, so if you start
it by hand SmartScreen may ask again. The previous version stays next to it as `Laterna.old.exe` until the new one has
started fine; if the new version ever does not start, quit Laterna and rename `Laterna.old.exe` back to `Laterna.exe` (and turn off **Update automatically**, or it will update again).

## Your Telegram account

Telegram monitors accounts that sign in through unofficial apps. Laterna mostly reads public channels (and the comments under their posts), sends only its backups to your Saved Messages, downloads only a few files at a time
and respects Telegram's rate limits, but we cannot guarantee that Telegram will never limit your
account. Use at your own risk.

## Content and copyright

Laterna does not host, provide or re-upload any images. It downloads files posted in a Telegram channel you choose (in
its posts or, for originals, in the comments under them — by the channel or an admin of its discussion group), to your own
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
[CONTRIBUTING](CONTRIBUTING.md). Builds published before 8 December 2026 in the Releases of the earlier repository at
this address (0.2.0-rc.x, 0.3.x, 0.4.0-dev) remain Official Builds under the license included with them: you may keep
using them and share them unmodified, as that license allows. They are no longer offered for download; please use the
current release. Third-party components: [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) (also in
the release zip and in the app: About → Third-party libraries).

Building and testing: [CONTRIBUTING](CONTRIBUTING.md#building-and-testing).

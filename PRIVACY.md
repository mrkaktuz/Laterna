# Laterna Privacy Policy

[Українською](PRIVACY.uk.md)

Effective date: 1 December 2026. Applies to Laterna for Windows and Laterna for Android.

## Short version

Laterna has no server. **The developer receives no data from you**: no analytics, no tracking, no crash reports. Everything Laterna stores stays on your device unless you save the log somewhere else yourself. Laterna talks to Telegram's servers and, to check for updates, to GitHub (you can turn that off on both): on Windows it also downloads them, on Android it only says that there is a new version. On Android you sign in with your phone number: it goes only to Telegram, and Laterna does not keep it.

## What Laterna stores on your device

On Windows, all files are in `%LocalAppData%\Laterna` for your Windows user. On Android, they are in Laterna's private app storage with the same names (see "On Android" below).

| Data | Why | Where | Protection |
|---|---|---|---|
| Telegram session (authorization key) | To stay signed in | `session.dat` (`session.pending.dat` while signing in) | Windows: encrypted with Windows DPAPI for your Windows user; a copy does not work under another Windows user. Android: encrypted with a key in the Android Keystore; a copy does not work on another phone |
| Settings (channels, mode, number or words, interval, how often to check the channels, cache limit, language; on Android also where to set the wallpaper, the network for automatic downloads and the theme) | To remember your choices | `settings.json` | Not encrypted, contains no secrets |
| Hidden images ("Don't show this") | Not to show them again | `hidden.json` | Not encrypted, contains only image identifiers |
| Post index and state (found images, channel titles, wallpaper on screen, the last 20 wallpapers shown for "Back", last update) | To update quickly and keep the order | `index.json`, `state.json` (and `paused` while the changes are paused; on Android also small marker files: `first-choice.pending` until you choose the first wallpaper, `tour-home-2.shown` and `tour-channel.shown` after the tours) | Not encrypted, contains no secrets |
| Images ticked in the gallery | To show them in "Selected images" | `selection.json` | Not encrypted, contains only public post data needed to download the image again (channel, post number, file ID, caption, file name, type and size) |
| Gallery previews (Telegram's small thumbnails) | Not to download them again | `thumbs\` | Up to 200 MB; the oldest are removed first |
| Channel titles and pictures (public data of the channels in your list; shown on the gallery tabs on Windows and in the list of channels on the home page on Android) | Not to download them again | titles in `index.json`, pictures in `avatars\` | One small picture per channel (≤ 256 KB), replaced when the channel changes it; after the channel leaves your list, removed the next time the gallery (on Android, any channel's page) is opened, or with all of Laterna's data |
| Downloaded images | To rotate wallpapers, also offline, and to show images you open in the gallery | `cache\` | Limited to the cache limit you set (2 GB by default); the oldest files no longer needed are removed first |
| Copies made from downloaded images (Android only) | To show the player's pictures and change the wallpaper quickly, without unpacking a large original every time | `cache\derived\` | Laterna makes them on the phone from images already downloaded; nothing extra is downloaded for them, and they are not sent anywhere. Each downloaded image gets a small copy (about 480 px wide). A copy fitted to your screen and to "How to fit" is kept only for at most three images: the current, the next and the previous one. Both kinds count towards the cache limit. A copy is removed together with its original (one left without its original is removed at the next start); a screen copy is also removed when its image is no longer the current, next or previous one, or when the screen size or "How to fit" changes |
| Downloaded update (Windows only) | To install a new Laterna version on the next start | `update\` | The new `Laterna.exe` with its `LICENSE.txt` and `THIRD-PARTY-NOTICES.txt` (from the zip checked against the SHA-256 published with the release) and `ready.json` with their version and hashes; removed after the update is installed or when you turn "Update automatically" off. After an update, `swapped.txt` holds the path of the previous version (`Laterna.old.exe` in the Laterna program folder; the path usually includes your Windows user name) until the new version has started fine; then both are removed. `update.json` keeps only the time and result of the last check and, during and after an installation, the version being installed, the number of attempts and a version that failed to install. The downloaded zip is deleted as soon as the files are taken out of it |
| Update check (Android only) | To show the "new version" banner again after a restart and not to show a hidden one again | `update\update.json` | Not encrypted: only the time and result of the last check, the newer version found and the version whose banner you hid (×) |
| Wallpaper IDs (Android only) | To tell whether the wallpaper on screen is Laterna's | `wallpaper-ids.json` | Not encrypted: only the system's wallpaper IDs and the path of the image Laterna set |
| Log file | To diagnose problems | `logs\laterna.log` (and the previous `laterna.log.1`) | Does not contain your phone number, login code, 2FA password or its hint, API keys or sign-in tokens |

If you turn on "Start with Windows", Laterna adds an entry named `Laterna` to `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`; turning it off removes it.

On Android, "Save log" (Settings → Diagnostics, a hidden section for reporting problems) writes a copy of the log (`laterna.log.1` and `laterna.log` as one text file) to the place you choose in the system's save dialog. Laterna does not send it anywhere; from then on it is an ordinary file in that place (if you choose a cloud folder, that service receives it). Besides events and errors, the log contains the names of your channels and some numbers about your screen. Check it before you give it to anyone: if you share it in GitHub Discussions, it becomes public.

**Signing in.** On Windows you sign in with a QR code, and Laterna does not ask for your phone number. On Android you sign in with your phone number and a login code (see the next section). On both, your 2FA password is checked using Telegram's protocol (SRP), so the password itself is not sent, and it is never saved to disk.

## Signing in on Android: your phone number

- **Why.** Laterna asks for your phone number, the login code Telegram sends you and, if you have one, your 2FA password only to sign you in to your own Telegram account. Laterna does not create Telegram accounts: if there is no account for the number, create one in the Telegram app first.
- **Where it goes.** Laterna sends the number and the code straight to Telegram's servers (MTProto, encrypted) and nowhere else. The developer never receives them. Telegram decides how to deliver the code: in the Telegram app, by SMS or by email. Telegram already has your number as part of your account and processes it under the Telegram Privacy Policy: https://telegram.org/privacy. Telegram may tell your other devices about the new sign-in and ask there whether it was you; if you answer that it wasn't, Telegram ends Laterna's session.
- **How long.** The number, the code and the password are kept only in the app's memory while you sign in and are no longer used once you are signed in; they leave the memory when Laterna is closed (the Telegram library keeps your account's details, including its number, in memory while the app runs). Laterna never writes them to disk, to `settings.json` or to the log, so they are not in any backup either. That is why, when you sign in again, Laterna fills in only the country code.
- **Country code.** To fill in the country code, Laterna reads the country of your SIM card on the phone (without one, the country of the mobile network; without either, the region of your system language). This needs no permission. The country is not saved and not sent anywhere by itself.
- What you type passes through your keyboard app, as in any app. That part is outside Laterna's control.

## On Android

- **Where the data is.** In Laterna's private app storage, which other apps cannot read. Laterna asks for no storage permission and asks for no permission while it runs. The permissions it declares: internet access; network state (to tell Wi-Fi from mobile data; Android also requires it for background work that needs a network); setting the wallpaper; and "run at startup" (`RECEIVE_BOOT_COMPLETED`), which Android requires to keep Laterna's scheduled wallpaper changes over a restart of the phone — Laterna itself does not start when the phone is switched on, Android only keeps the schedule. Tools that list permissions also show an internal one added by the AndroidX library (`…DYNAMIC_RECEIVER_NOT_EXPORTED_PERMISSION`); it lets only Laterna itself send messages to its own parts and gives access to nothing.
- **Session protection.** The session file is encrypted (AES-256-GCM) with a key kept in the Android Keystore. The key cannot be taken out of the phone, so a copy of the file does not open on another phone or after Laterna is reinstalled. Like any Telegram app on a linked device, the session gives access to your whole account; Laterna uses it only to read the channels you chose. Keep your phone locked.
- **Backups.** Laterna excludes all its data from Android backups: neither Google's cloud backup nor the transfer to a new phone takes the session, the settings or anything else. On a new phone or after reinstalling, sign in and set Laterna up again.
- **Wallpaper.** Android keeps its own copy of the wallpaper on screen, as with any wallpaper. Laterna asks Android not to include that image in its wallpaper backup.
- **Uninstalling Laterna does not end the session.** Uninstalling Laterna (or "Clear storage" in Android settings) deletes its files from the phone, but the session in Telegram stays. Before uninstalling, choose **"Sign out of Telegram"** in Laterna. If Laterna is already gone, end the session in Telegram: Settings → Devices → "Laterna on Android" → Terminate.
- **Background work.** Android runs two scheduled tasks for Laterna, also while Laterna is closed: changing the wallpaper at your interval from the images already downloaded (no network), and fetching new images from your channels about as often as you choose in Settings → Check channels (1, 3, 6 or 12 hours; every 3 hours by default) — by default only on Wi-Fi or another network Android does not mark as metered, or on any network if you choose "Any network" in Settings → Download new pictures. These requests go to Telegram from your account, as in "What is sent and to whom". After it, with "Check for updates" on and a check due, Laterna also asks GitHub whether there is a new version (see "Updates (Android)"). After "Sign out of Telegram" the wallpaper keeps changing from the images already downloaded, without any requests to Telegram. Uninstalling Laterna, "Clear storage" or "Force stop" in Android settings stops the tasks (after "Force stop", until you open Laterna again).
- **Network.** On Android, Laterna connects to Telegram's servers, including in the background, and — with "Check for updates" on — every 3 hours to GitHub (see "Updates (Android)").

## What is sent and to whom

Laterna connects to **Telegram servers** (MTProto), using your account (on Android also in the background, see "On Android"), to sign in (on Android, with your phone number and the login code), to read the public channels you chose and to download their images and image previews (including those you browse in the gallery) and the channels' small pictures (on Windows for the gallery tabs; on Android the home page downloads them for every channel in your list, once per picture version). Laterna checks the channels for new posts about every 3 hours (on Android you choose 1, 3, 6 or 12 hours in Settings → Check channels), and also when you refresh by hand, change the settings or the connection comes back (on Windows also at start; on Android the automatic checks, including those after a change of the settings, follow "Download new pictures": by default they wait for Wi-Fi). These requests come from your account, so Telegram can see which channels and images it requests. In your list of devices Telegram shows the session as "Laterna on Windows" or "Laterna on Android". Telegram processes this data under the Telegram Privacy Policy: https://telegram.org/privacy. Laterna does not join channels, send messages or change anything in your account. Like any Telegram app on a linked device, the session gives access to your whole account; Laterna uses it only to read the channels you chose. Keep your Windows account or your phone protected.

**Updates (Windows).** With "Update automatically" on (Advanced; on by default), Laterna asks GitHub every 3 hours (at start or later while it runs; after a failed check, again an hour later) whether there is a new version of Laterna (`api.github.com`), and downloads it from GitHub Releases (`github.com` and GitHub's file servers `objects.githubusercontent.com`, `release-assets.githubusercontent.com`). These requests carry no account or user data: no Telegram data, no settings, only Laterna's name and version in the User-Agent. Like any web request, GitHub sees your IP address; GitHub processes it under the GitHub General Privacy Statement: https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement. The developer sees only totals that GitHub shows: downloads of each release file and views and visitors of the repository's pages (if you open them) — never who. Turn "Update automatically" off and Laterna makes no requests to GitHub at all; test builds never make them.

**Updates (Android).** With "Check for updates" on (in Settings; on by default), Laterna asks GitHub every 3 hours (`api.github.com`; at start, later while the app is open, or after the background check of the channels; after a failed check, again an hour later) whether there is a new version, and if so says it on the home page and in About. It downloads and installs nothing itself: "Open" shows the release page in your browser, and you install the new APK yourself. The request carries the same as on Windows (Laterna's name and version in the User-Agent; GitHub sees your IP address, see above). Turn "Check for updates" off and Laterna on Android makes no requests to GitHub; test builds never make them.

Links in "About Laterna" (source code, Bugs and ideas, this policy, license) open GitHub in your browser. If you write in GitHub Discussions, the GitHub General Privacy Statement applies.

## How to delete your data

1. In Laterna, choose **"Sign out of Telegram"**. This deletes the session file and ends the session on Telegram's side (without internet it is deleted only on this device: then end it in Telegram, step 3).
2. Windows: quit Laterna and delete the folder `%LocalAppData%\Laterna`. If "Start with Windows" was on, turn it off first (or delete the `Laterna` entry named above). Android: after signing out, uninstall Laterna, or clear its data in Android settings → Apps → Laterna → Storage → Clear storage.
3. You can also end the session in Telegram: Settings → Devices → "Laterna on Windows" or "Laterna on Android" → Terminate.

Your Telegram account data is managed by Telegram. Use Telegram's tools to exercise your rights over it.

## Children

Laterna is not intended for children. Telegram's age requirements apply.

## Changes

We will update this page and its effective date if Laterna's behavior changes. Contact: [GitHub Discussions](https://github.com/mrkaktuz/Laterna/discussions).

Laterna is an unofficial app and is not affiliated with Telegram.

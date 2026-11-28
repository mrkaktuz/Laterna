# Security policy

## Supported versions

Only the latest release in [Releases](https://github.com/mrkaktuz/Laterna/releases) gets security fixes. Pre-releases (`-rc`) are fixed by the next pre-release or release.

## Reporting a vulnerability

Please report it **privately** on GitHub: the **Security** tab → **Report a vulnerability**
(https://github.com/mrkaktuz/Laterna/security/advisories/new). Only the maintainer sees the report there.

**Do not** report vulnerabilities in Discussions, issues or pull requests: they are public.

Please include:
- the Laterna version (About → version) and your Windows or Android version;
- what an attacker can do and the steps to reproduce it;
- a proof of concept, if you have one.

Never include real session files (`session.dat`), API keys, phone numbers, passwords or other personal data, including your own. Use a test Telegram account.

English or Ukrainian is fine.

## What to expect

Laterna is maintained by one person in their spare time, so these are aims, not guarantees:
- an acknowledgement within 7 days;
- an assessment and, if the report is confirmed, a plan for a fix;
- a fix in a new release, then a published GitHub security advisory. You are credited there if you wish.

There is no bug bounty.

Please keep the details private until a fix is released or 90 days have passed since your report, whichever comes first. If you need more time, tell us in the report.

## Scope

In scope: the source code in this repository and official builds from Releases, including the self-update.

Not in scope:
- Telegram itself, its apps and its servers: report those to Telegram;
- third-party libraries: report those to their authors (tell us too if Laterna is affected);
- builds that were not published in this repository's Releases;
- known limitations described in the README: builds are not code-signed; the SHA-256 file guards against a damaged download, not a malicious release; Telegram API keys built into official builds can be recovered by a determined person. The keys identify the app, not a user, and using them elsewhere is forbidden by LICENSE (section 5).

## Good-faith research

Test only on your own devices and your own Telegram account. Do not access other people's data or accounts, do not disrupt Telegram or GitHub, and stop as soon as you reach data that is not yours. The Licensor will not take legal action against research that follows this policy and is reported here first. This applies only to the Licensor's own rights. It cannot permit you to break the law or the terms of Telegram or GitHub.

# Contributing to Laterna

Thank you for wanting to help. Please read this first. Laterna is **source-available, not open source** (see LICENSE).

## Bugs, ideas, questions

Use **GitHub Discussions**. Please do not paste logs or screenshots that contain your phone number, username, chat names or other personal data.

## Code contributions

Pull requests from outside contributors are not open yet. Until they are, please describe your idea or fix in GitHub Discussions (text only, no code or builds). This section describes how it will work once they open.

1. Fork the repository on GitHub. The fork exists only to prepare a pull request.
2. Make your change in a branch and open a pull request to the main repository.
3. Sign the Contributor License Agreement (below) by the comment shown at the end of this file. Pull requests without a signed CLA cannot be merged.
4. Do not publish builds of your fork, attach binaries to its releases, or share them. See LICENSE, sections 4–5.

### Testing your change locally

To run the app locally you need your **own** Telegram API credentials:

1. Get your own `api_id` and `api_hash` at https://my.telegram.org → "API development tools". Telegram requires every app and developer to use their own credentials.
2. Set them as the environment variables `TWP_API_ID` and `TWP_API_HASH` before starting the app (never commit them).
3. Use your local build only to test your contribution. Use a test account if possible: Telegram watches accounts that log in through unofficial clients, and aggressive requests can lead to limits.

Never commit API credentials, session files, settings or cached images.

### Building and testing

- The .NET SDK named in `global.json` (10.0); for the Android head also the `android` workload (`dotnet workload install android`).
- Tests (Linux or Windows): `dotnet test --project tests/Twp.Core.Tests`, `tests/Twp.Telegram.Tests`, `tests/Twp.App.Tests`, `tests/Twp.App.UiTests` (renders every UI state headless and checks the layout); on Windows also `tests/Twp.Desktop.Tests`.
- Windows build: `dotnet publish src/Twp.Desktop -c Release -r win-x64 -o publish -p:TwpOwnKeys=false`.
- Android build: `dotnet build src/Twp.Android -c Release`.
- A build without your own keys starts but cannot sign in; set `TWP_API_ID` / `TWP_API_HASH` as above. Official builds are made and signed only by the CI of this repository (see `.github/workflows/ci.yml`).

## Contributor License Agreement (CLA), version 1.0

By signing this CLA, you ("Contributor") agree to the following with the Licensor as defined in LICENSE (the author publishing under the pseudonym "YYdev", and any successor to the author's rights) for every Contribution you submit to the Official Repository (as defined in LICENSE) now or in the future:

1. **Original work.** Each Contribution is your original work, or you otherwise have the right to submit it under this CLA. If your employer or client has rights in your work, you have their permission to submit it, or they have waived those rights.
2. **License to the Licensor.** You grant the Licensor a perpetual, worldwide, non-exclusive, royalty-free, irrevocable license to use, reproduce, modify, adapt, publish, distribute, sublicense and relicense your Contribution, and works based on it, under any terms, including the Laterna Source-Available License, app store terms and any future license, commercial or not.
3. **Patents.** You grant the Licensor and recipients of the Software a perpetual, worldwide, non-exclusive, royalty-free, irrevocable patent license for your Contribution, to the extent your patent claims are necessarily infringed by your Contribution alone or combined with the Software.
4. **Third-party code.** If your Contribution includes third-party material, you will clearly identify it and its license in the pull request. Code under GPL, LGPL, AGPL or other licenses incompatible with LICENSE will not be accepted.
5. **Your rights stay yours.** You keep the copyright in your Contribution and may use it elsewhere. Your authorship is recorded in the git history.
6. **No obligation.** The Licensor is not required to accept or use any Contribution.
7. **No warranty.** Contributions are provided "as is", except for the statements in point 1.
8. **Governing law.** This CLA is governed by the laws of Ukraine.

To sign, comment in your pull request: *"I have read the CLA (version 1.0) in CONTRIBUTING.md and I agree to it."*

#!/usr/bin/env bash
# Signs an unsigned APK outside the build (stage 3, I0; in CI a job of its own, where no dotnet runs): the key and its
# passwords are seen only here, never by the packages' build code. Keeps only the given ABI (the release ships arm64-v8a), aligns for 16 KB pages, signs, verifies.
# Key: TWP_ANDROID_KEYSTORE_FILE, TWP_ANDROID_KEY_ALIAS, TWP_ANDROID_STORE_PASS, TWP_ANDROID_KEY_PASS (environment).
# Usage: tools/android-sign.sh <unsigned.apk> <signed.apk> [abi]
set -euo pipefail
in=$1; out=$2; abi=${3:-}
: "${TWP_ANDROID_KEYSTORE_FILE:?}" "${TWP_ANDROID_KEY_ALIAS:?}" "${TWP_ANDROID_STORE_PASS:?}" "${TWP_ANDROID_KEY_PASS:?}"
bt=$(ls -d "${ANDROID_HOME:?}"/build-tools/* | sort -V | tail -1)
work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
src=$in
if [ -n "$abi" ]; then python3 -I "$(dirname "$0")/check_apk.py" keep-abi "$in" "$work/abi.apk" "$abi"; src=$work/abi.apk; fi
"$bt/zipalign" -f -P 16 4 "$src" "$work/aligned.apk"
"$bt/apksigner" sign --ks "$TWP_ANDROID_KEYSTORE_FILE" --ks-key-alias "$TWP_ANDROID_KEY_ALIAS" \
  --ks-pass env:TWP_ANDROID_STORE_PASS --key-pass env:TWP_ANDROID_KEY_PASS --v4-signing-enabled false \
  --out "$out" "$work/aligned.apk"
"$bt/apksigner" verify "$out"
if [ -n "$abi" ]; then
  # The kept ABI is really in the signed APK (a release without native code would not start).
  "$bt/aapt2" dump badging "$out" | grep -qx "native-code: '$abi'" || { echo "no native code for $abi only in $out"; exit 1; }
fi

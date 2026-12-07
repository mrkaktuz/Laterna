#!/usr/bin/env bash
# Prints the SHA-256 of the APK's signing certificate (lowercase hex, no colons) — whatever form apksigner's output
# takes. Fails, showing apksigner's output (certificates are public), when it finds none.
# Usage: tools/apk-cert.sh <apk>
set -euo pipefail
bt=$(ls -d "${ANDROID_HOME:?}"/build-tools/* | sort -V | tail -1)
out=$("$bt/apksigner" verify --print-certs -v "$1" 2>&1) || { echo "$out" | head -40 >&2; exit 1; }
got=$(printf '%s\n' "$out" | grep -iE 'certificate SHA-256 digest' | head -1 | sed -E 's/.*[Dd]igest:[[:space:]]*//' | tr -d ' :' | tr 'A-F' 'a-f')
if ! [[ "$got" =~ ^[0-9a-f]{64}$ ]]; then echo "no certificate SHA-256 in apksigner's output:" >&2; echo "$out" | head -40 >&2; exit 1; fi
echo "$got"

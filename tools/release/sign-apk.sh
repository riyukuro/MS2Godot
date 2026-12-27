#!/bin/bash
# Signs the client's APK with the release key and checks that it is that key (the sign job of .github/workflows/client.yml):
#
#   tools/release/sign-apk.sh <unsigned.apk> <signed.apk>
#
# The whole job is this one file: client.yml names its SHA-256 and runs nothing else that comes from the repository or the build. A
# change here changes that line too (tools/release/test_workflows.py compares them).
#
# Environment: ANDROID_KEYSTORE_BASE64, ANDROID_KEYSTORE_PASSWORD  the keystore and its password (the job's secrets), or
#              ANDROID_KEYSTORE_FILE, ANDROID_KEYSTORE_PASSWORD_FILE  their files, on the machine that keeps them
#              APKSIGNER  apksigner of build-tools that are there already (default: fetched, pinned as in engine/android-sdk.txt)
# The password never stands in a command line. The keystore is written to a folder of its own under $RUNNER_TEMP, readable for this
# user only, and removed at the end, also after a failure. Nothing of either is printed.
set -euo pipefail
set +x
umask 077
CERTIFICATE=07b278b57c1f02844da50113a048868fd7ebc107940d985f916159aa834f8716
ALIAS=ms2godot
TOOLS_URL=https://dl.google.com/android/repository/build-tools_r36.1_linux.zip
TOOLS_SHA256=a7b5889e4a79fcf3b0976bef40d401f4240fb1eed891d9d91169da1111e11d78

# the secrets leave the environment before any program starts
key=${ANDROID_KEYSTORE_BASE64:-} password=${ANDROID_KEYSTORE_PASSWORD:-}
unset ANDROID_KEYSTORE_BASE64 ANDROID_KEYSTORE_PASSWORD
password=${password%%[$'\r\n']*}    # the first line, as apksigner reads it from a file: a line end may have come along
in=${1:?usage: sign-apk.sh <unsigned.apk> <signed.apk>}
out=${2:?usage: sign-apk.sh <unsigned.apk> <signed.apk>}
[ -f "$in" ] || { echo "sign-apk.sh: no $in" >&2; exit 2; }
if [ -n "$key" ]; then [ -n "$password" ] || { echo "sign-apk.sh: no password for the keystore" >&2; exit 2; }
else [ -f "${ANDROID_KEYSTORE_FILE:-}" ] && [ -f "${ANDROID_KEYSTORE_PASSWORD_FILE:-}" ] || { echo "sign-apk.sh: no keystore" >&2; exit 2; }; fi
tmp=$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/sign.XXXXXX")
trap 'rm -rf -- "$tmp"' EXIT

signer=${APKSIGNER:-}
if [ -z "$signer" ]; then
    curl -fsSL --retry 3 --connect-timeout 20 -o "$tmp/tools.zip" "$TOOLS_URL"
    echo "$TOOLS_SHA256  $tmp/tools.zip" | sha256sum -c --quiet
    unzip -q "$tmp/tools.zip" -d "$tmp"
    signer=$(echo "$tmp"/android-*/apksigner)
fi

if [ -n "$key" ]; then
    store=$tmp/release.keystore
    printf '%s' "$key" | base64 -d > "$store" 2> /dev/null || { echo "sign-apk.sh: ANDROID_KEYSTORE_BASE64 is not base64" >&2; exit 1; }
    key=
    pass=env:MS2_APK_PASSWORD
else
    store=$ANDROID_KEYSTORE_FILE
    pass=file:$ANDROID_KEYSTORE_PASSWORD_FILE
fi
# Android 7 and later read signature schemes 2 and 3, so there is no v1 one (files in META-INF)
MS2_APK_PASSWORD=$password "$signer" sign --ks "$store" --ks-key-alias "$ALIAS" --ks-pass "$pass" \
    --v1-signing-enabled false --v2-signing-enabled true --v3-signing-enabled true --v4-signing-enabled false \
    --out "$tmp/signed.apk" "$in"
password=
if [ "$store" = "$tmp/release.keystore" ]; then rm -f -- "$store"; fi

"$signer" verify --print-certs "$tmp/signed.apk" > "$tmp/certs.txt"
got=$(sed -n 's/^.*certificate SHA-256 digest: *//p' "$tmp/certs.txt" | sort -u)
[ "$got" = "$CERTIFICATE" ] || { echo "sign-apk.sh: signed with another certificate: $got" >&2; exit 1; }
mv "$tmp/signed.apk" "$out"
chmod 644 "$out"
echo "sign-apk.sh: $out is signed with the release certificate ($CERTIFICATE)"

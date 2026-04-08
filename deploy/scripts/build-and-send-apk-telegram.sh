#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/../.." && pwd)"

BOT_TOKEN="${BOT_TOKEN:-}"
CHAT_ID="${CHAT_ID:-}"
BOT_TOKEN="$(printf '%s' "${BOT_TOKEN}" | tr -d '\r\n[:space:]')"
CHAT_ID="$(printf '%s' "${CHAT_ID}" | tr -d '\r\n[:space:]')"

if [[ -z "${BOT_TOKEN}" ]]; then
  echo "BOT_TOKEN is required."
  echo "Example: BOT_TOKEN='123456:abc' CHAT_ID='12345' bash deploy/scripts/build-and-send-apk-telegram.sh"
  exit 1
fi

if [[ -z "${CHAT_ID}" ]]; then
  echo "CHAT_ID is required."
  echo "Example: BOT_TOKEN='123456:abc' CHAT_ID='12345' bash deploy/scripts/build-and-send-apk-telegram.sh"
  exit 1
fi

export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$HOME/.dotnet/tools:$PATH"
export ANDROID_SDK_ROOT="${ANDROID_SDK_ROOT:-/opt/android-sdk}"
export PATH="$PATH:$ANDROID_SDK_ROOT/cmdline-tools/latest/bin:$ANDROID_SDK_ROOT/platform-tools"

KS_FILE="${APPFOOD_ANDROID_KEYSTORE_PATH:-$HOME/appfood-build/secrets/appfood-test.keystore}"
STORE_PASS="${APPFOOD_ANDROID_KEYSTORE_PASSWORD:-}"
KEY_PASS="${APPFOOD_ANDROID_KEY_PASSWORD:-}"
ALIAS="${APPFOOD_ANDROID_KEY_ALIAS:-appfood-release}"

if [[ -z "${STORE_PASS}" || -z "${KEY_PASS}" ]]; then
  echo "APPFOOD_ANDROID_KEYSTORE_PASSWORD and APPFOOD_ANDROID_KEY_PASSWORD are required."
  exit 1
fi

if [[ ! -f "${KS_FILE}" ]]; then
  echo "Keystore not found: ${KS_FILE}"
  exit 1
fi

cd "${REPO_ROOT}"

OUT_DIR="$HOME/appfood-build/artifacts/apk-tg-$(date +%Y%m%d-%H%M%S)"
mkdir -p "${OUT_DIR}"

echo "[1/4] Restoring AppFood..."
dotnet restore AppFood/AppFood.csproj --configfile NuGet.Config -v minimal

echo "[2/4] Publishing signed arm64 APK..."
dotnet publish AppFood/AppFood.csproj -c Release -f net10.0-android -r android-arm64 --no-restore \
  -p:AndroidPackageFormats=apk \
  -p:RuntimeIdentifier=android-arm64 \
  -p:RuntimeIdentifiers=android-arm64 \
  -p:DebugType=None \
  -p:DebugSymbols=false \
  -p:AndroidKeyStore=true \
  -p:AndroidSigningKeyStore="${KS_FILE}" \
  -p:AndroidSigningStorePass="${STORE_PASS}" \
  -p:AndroidSigningKeyAlias="${ALIAS}" \
  -p:AndroidSigningKeyPass="${KEY_PASS}" \
  -o "${OUT_DIR}"

APK_PATH="$(find "${OUT_DIR}" -type f -name '*Signed.apk' | head -n1 || true)"
if [[ -z "${APK_PATH}" || ! -f "${APK_PATH}" ]]; then
  echo "Signed APK not found in ${OUT_DIR}"
  exit 1
fi

APK_SIZE_BYTES="$(stat -c%s "${APK_PATH}")"
APK_SIZE_MB="$(awk "BEGIN { printf \"%.2f\", ${APK_SIZE_BYTES}/1024/1024 }")"
echo "[3/4] APK ready: ${APK_PATH} (${APK_SIZE_MB} MB)"

# Telegram bots have size limits for sendDocument. Keep a safe threshold.
MAX_MB=49
if awk "BEGIN { exit !(${APK_SIZE_BYTES} > ${MAX_MB}*1024*1024) }"; then
  echo "APK is larger than ${MAX_MB} MB and may fail with Telegram 413."
  echo "Try stronger shrinking, or send via HTTPS artifact hosting."
  exit 1
fi

echo "[4/4] Sending to Telegram..."
GET_ME_JSON="$(curl -sS "https://api.telegram.org/bot${BOT_TOKEN}/getMe")"
if [[ "${GET_ME_JSON}" != *'"ok":true'* ]]; then
  echo "Telegram token check failed:"
  echo "${GET_ME_JSON}"
  exit 1
fi

SEND_JSON="$(curl -sS -X POST "https://api.telegram.org/bot${BOT_TOKEN}/sendDocument" \
  -F "chat_id=${CHAT_ID}" \
  -F "caption=Delvian arm64 signed APK $(date -u +%Y-%m-%dT%H:%M:%SZ)" \
  -F "document=@${APK_PATH}")"

if [[ "${SEND_JSON}" != *'"ok":true'* ]]; then
  echo "Telegram sendDocument failed:"
  echo "${SEND_JSON}"
  exit 1
fi

echo "Done. APK sent to Telegram chat ${CHAT_ID}."
echo "Local APK: ${APK_PATH}"

#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 1 ]]; then
  echo "Usage: $0 /path/to/new-jwt-keyring.json"
  exit 1
fi

NEW_KEYRING="$1"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DEPLOY_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
TARGET="${DEPLOY_ROOT}/secrets/appfood_jwt_keyring.json"

if [[ ! -f "${NEW_KEYRING}" ]]; then
  echo "File not found: ${NEW_KEYRING}"
  exit 1
fi

install -m 600 "${NEW_KEYRING}" "${TARGET}"
echo "JWT key ring updated at ${TARGET}"
echo "No container restart required: API reloads key ring automatically (cache TTL ~30s)."

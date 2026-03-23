#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 1 ]]; then
  echo "Usage: $0 /path/to/new-gigachat-key.txt"
  exit 1
fi

NEW_KEY_FILE="$1"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DEPLOY_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
TARGET="${DEPLOY_ROOT}/secrets/gigachat_api_key.txt"

if [[ ! -f "${NEW_KEY_FILE}" ]]; then
  echo "File not found: ${NEW_KEY_FILE}"
  exit 1
fi

install -m 600 "${NEW_KEY_FILE}" "${TARGET}"
echo "GigaChat key updated at ${TARGET}"
echo "No container restart required: API reloads key on next AI request."

#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DEPLOY_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"

ENV_FILE="${DEPLOY_ROOT}/.env.prod"
SECRETS_DIR="${DEPLOY_ROOT}/secrets"

fail() {
  echo "Preflight failed: $1"
  exit 1
}

read_env_value() {
  local key="$1"
  if [[ ! -f "${ENV_FILE}" ]]; then
    echo ""
    return
  fi

  grep -E "^${key}=" "${ENV_FILE}" | tail -n1 | cut -d'=' -f2- | tr -d '\r\n'
}

require_non_empty_file() {
  local path="$1"
  local label="$2"

  [[ -f "${path}" ]] || fail "${label} file not found: ${path}"
  [[ -s "${path}" ]] || fail "${label} file is empty: ${path}"
}

[[ -f "${ENV_FILE}" ]] || fail "Missing ${ENV_FILE}. Copy deploy/.env.prod.example and fill values."

require_non_empty_file "${SECRETS_DIR}/appfood_jwt_keyring.json" "JWT key ring"
require_non_empty_file "${SECRETS_DIR}/appfood_db_encryption_key.txt" "DB encryption key"
require_non_empty_file "${SECRETS_DIR}/gigachat_api_key.txt" "GigaChat API key"

ALLOWED_HOSTS="$(read_env_value "APPFOOD_ALLOWED_HOSTS")"
[[ -n "${ALLOWED_HOSTS}" ]] || fail "APPFOOD_ALLOWED_HOSTS must be set in ${ENV_FILE}"
[[ "${ALLOWED_HOSTS}" != "*" ]] || fail "APPFOOD_ALLOWED_HOSTS cannot be '*' in production"

CORS_1="$(read_env_value "APPFOOD_CORS_ORIGIN_1")"
CORS_2="$(read_env_value "APPFOOD_CORS_ORIGIN_2")"
CORS_3="$(read_env_value "APPFOOD_CORS_ORIGIN_3")"
[[ -n "${CORS_1}" ]] || fail "APPFOOD_CORS_ORIGIN_1 must be set in ${ENV_FILE}"
[[ -n "${CORS_2}" ]] || fail "APPFOOD_CORS_ORIGIN_2 must be set in ${ENV_FILE}"
[[ "${CORS_1}" =~ ^https:// ]] || fail "APPFOOD_CORS_ORIGIN_1 must start with https://"
[[ "${CORS_2}" =~ ^https:// ]] || fail "APPFOOD_CORS_ORIGIN_2 must start with https://"
if [[ -n "${CORS_3}" ]]; then
  [[ "${CORS_3}" =~ ^https:// ]] || fail "APPFOOD_CORS_ORIGIN_3 must start with https://"
fi

PROXY_1="$(read_env_value "APPFOOD_TRUSTED_PROXY_1")"
[[ -n "${PROXY_1}" ]] || fail "APPFOOD_TRUSTED_PROXY_1 must be set in ${ENV_FILE}"

echo "Preflight OK: env and required secret files are present."

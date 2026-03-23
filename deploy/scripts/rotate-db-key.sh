#!/usr/bin/env bash
set -euo pipefail

if [[ $# -lt 1 || $# -gt 2 ]]; then
  echo "Usage: $0 /path/to/new-db-key.txt [prod|highload]"
  exit 1
fi

NEW_KEY_FILE="$1"
DEPLOY_MODE="${2:-prod}"
if [[ ! -f "${NEW_KEY_FILE}" ]]; then
  echo "File not found: ${NEW_KEY_FILE}"
  exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DEPLOY_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
ENV_FILE="${DEPLOY_ROOT}/.env.prod"
CURRENT_KEY_FILE="${DEPLOY_ROOT}/secrets/appfood_db_encryption_key.txt"

case "${DEPLOY_MODE}" in
  prod)
    COMPOSE_FILE="${DEPLOY_ROOT}/docker/docker-compose.prod.yml"
    SERVICES=(appfood-api)
    HEALTH_ENDPOINTS=("http://127.0.0.1:5032/healthz")
    ;;
  highload)
    COMPOSE_FILE="${DEPLOY_ROOT}/docker/docker-compose.highload.yml"
    SERVICES=(appfood-api-1 appfood-api-2 appfood-api-3)
    HEALTH_ENDPOINTS=(
      "http://127.0.0.1:5101/healthz"
      "http://127.0.0.1:5102/healthz"
      "http://127.0.0.1:5103/healthz"
    )
    ;;
  *)
    echo "Unsupported mode '${DEPLOY_MODE}'. Use 'prod' or 'highload'."
    exit 1
    ;;
esac

if [[ ! -f "${CURRENT_KEY_FILE}" ]]; then
  echo "Current DB key file not found: ${CURRENT_KEY_FILE}"
  exit 1
fi

OLD_KEY="$(tr -d '\r\n' < "${CURRENT_KEY_FILE}")"
if [[ -z "${OLD_KEY}" ]]; then
  echo "Current DB key is empty. Aborting."
  exit 1
fi

install -m 600 "${NEW_KEY_FILE}" "${CURRENT_KEY_FILE}"
echo "DB key file updated. Running rolling restart with previous key for SQLCipher rekey..."

APPFOOD_DB_ENCRYPTION_KEY_PREVIOUS="${OLD_KEY}" \
docker compose --env-file "${ENV_FILE}" -f "${COMPOSE_FILE}" up -d --force-recreate "${SERVICES[@]}"

for endpoint in "${HEALTH_ENDPOINTS[@]}"; do
  for _ in {1..20}; do
    if curl -fsS "${endpoint}" >/dev/null; then
      break
    fi
    sleep 2
  done
done

for endpoint in "${HEALTH_ENDPOINTS[@]}"; do
  curl -fsS "${endpoint}" >/dev/null
done

echo "Rekey restart is healthy. Clearing previous key from runtime environment..."

APPFOOD_DB_ENCRYPTION_KEY_PREVIOUS="" \
docker compose --env-file "${ENV_FILE}" -f "${COMPOSE_FILE}" up -d --force-recreate "${SERVICES[@]}"

echo "DB key rotation completed."

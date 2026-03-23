#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DEPLOY_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"

ENV_FILE="${DEPLOY_ROOT}/.env.prod"
COMPOSE_FILE="${DEPLOY_ROOT}/docker/docker-compose.prod.yml"

if [[ ! -f "${ENV_FILE}" ]]; then
  echo "Missing ${ENV_FILE}. Copy deploy/.env.prod.example and fill values."
  exit 1
fi

bash "${SCRIPT_DIR}/preflight-prod.sh"

echo "[1/3] Building and starting AppFood API container..."
docker compose --env-file "${ENV_FILE}" -f "${COMPOSE_FILE}" up -d --build

echo "[2/3] Waiting for API health endpoint..."
for _ in {1..20}; do
  if curl -fsS "http://127.0.0.1:5032/healthz" >/dev/null; then
    echo "API is healthy."
    break
  fi
  sleep 2
done

if ! curl -fsS "http://127.0.0.1:5032/healthz" >/dev/null; then
  echo "API health check failed."
  exit 1
fi

echo "[3/3] Done."
docker compose --env-file "${ENV_FILE}" -f "${COMPOSE_FILE}" ps

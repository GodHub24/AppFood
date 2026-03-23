#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
DEPLOY_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"

ENV_FILE="${DEPLOY_ROOT}/.env.prod"
COMPOSE_FILE="${DEPLOY_ROOT}/docker/docker-compose.highload.yml"

if [[ ! -f "${ENV_FILE}" ]]; then
  echo "Missing ${ENV_FILE}. Copy deploy/.env.prod.example and fill values."
  exit 1
fi

bash "${SCRIPT_DIR}/preflight-prod.sh"

echo "SQLite note: replicas share one encrypted DB file. This improves read throughput,"
echo "but write-heavy traffic is still bounded by SQLite single-writer semantics."

echo "[1/4] Building and starting 3 API replicas..."
docker compose --env-file "${ENV_FILE}" -f "${COMPOSE_FILE}" up -d --build

echo "[2/4] Waiting for local ports 5101-5103..."
for port in 5101 5102 5103; do
  for _ in {1..20}; do
    if curl -fsS "http://127.0.0.1:${port}/healthz" >/dev/null; then
      echo "Replica on :${port} is healthy."
      break
    fi
    sleep 2
  done
done

echo "[3/4] Validate all replicas..."
for port in 5101 5102 5103; do
  curl -fsS "http://127.0.0.1:${port}/healthz" >/dev/null
done

echo "[4/4] Done."
docker compose --env-file "${ENV_FILE}" -f "${COMPOSE_FILE}" ps

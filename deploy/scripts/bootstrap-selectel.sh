#!/usr/bin/env bash
set -euo pipefail

if [[ "${EUID}" -ne 0 ]]; then
  echo "Run as root: sudo bash deploy/scripts/bootstrap-selectel.sh"
  exit 1
fi

if [[ ! -f /etc/os-release ]] || ! grep -qi "ubuntu" /etc/os-release; then
  echo "This script is intended for Ubuntu."
  exit 1
fi

export DEBIAN_FRONTEND=noninteractive

echo "[1/6] Installing base packages..."
apt update
apt install -y ca-certificates curl gnupg git nginx certbot python3-certbot-nginx ufw

if ! command -v docker >/dev/null 2>&1; then
  echo "[2/6] Installing Docker from official repository..."
  install -m 0755 -d /etc/apt/keyrings

  if [[ ! -f /etc/apt/keyrings/docker.gpg ]]; then
    curl -fsSL https://download.docker.com/linux/ubuntu/gpg \
      | gpg --dearmor -o /etc/apt/keyrings/docker.gpg
    chmod a+r /etc/apt/keyrings/docker.gpg
  fi

  . /etc/os-release
  echo \
    "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.gpg] https://download.docker.com/linux/ubuntu ${VERSION_CODENAME} stable" \
    > /etc/apt/sources.list.d/docker.list

  apt update
  apt install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
else
  echo "[2/6] Docker is already installed. Skipping."
fi

echo "[3/6] Enabling services..."
systemctl enable --now docker
systemctl enable --now nginx
systemctl enable --now certbot.timer

echo "[4/6] Configuring firewall..."
ufw allow OpenSSH >/dev/null
ufw allow 80/tcp >/dev/null
ufw allow 443/tcp >/dev/null
if ! ufw status | grep -q "Status: active"; then
  ufw --force enable
fi

echo "[5/6] Service status:"
systemctl is-active docker >/dev/null && echo "  docker: active"
systemctl is-active nginx >/dev/null && echo "  nginx: active"
systemctl is-active certbot.timer >/dev/null && echo "  certbot.timer: active"

echo "[6/6] Done."
echo "Server bootstrap completed."

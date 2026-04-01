#!/usr/bin/env bash
set -euo pipefail

if [[ "${EUID}" -ne 0 ]]; then
  echo "Run as root: sudo bash deploy/scripts/setup-cicd-user.sh <public-key-file> [user]"
  exit 1
fi

if [[ $# -lt 1 || $# -gt 2 ]]; then
  echo "Usage: $0 <public-key-file> [user]"
  exit 1
fi

PUBLIC_KEY_FILE="$1"
DEPLOY_USER="${2:-appfood-deploy}"
APP_ROOT="/opt/appfood"

if [[ ! -f "${PUBLIC_KEY_FILE}" ]]; then
  echo "Public key file not found: ${PUBLIC_KEY_FILE}"
  exit 1
fi

if ! id -u "${DEPLOY_USER}" >/dev/null 2>&1; then
  useradd --create-home --shell /bin/bash "${DEPLOY_USER}"
fi

usermod -aG docker "${DEPLOY_USER}"

install -d -m 700 -o "${DEPLOY_USER}" -g "${DEPLOY_USER}" "/home/${DEPLOY_USER}/.ssh"
AUTHORIZED_KEYS="/home/${DEPLOY_USER}/.ssh/authorized_keys"
touch "${AUTHORIZED_KEYS}"
chown "${DEPLOY_USER}:${DEPLOY_USER}" "${AUTHORIZED_KEYS}"
chmod 600 "${AUTHORIZED_KEYS}"

if ! grep -F -x -f "${PUBLIC_KEY_FILE}" "${AUTHORIZED_KEYS}" >/dev/null 2>&1; then
  cat "${PUBLIC_KEY_FILE}" >> "${AUTHORIZED_KEYS}"
fi

if [[ -d "${APP_ROOT}" ]]; then
  chown -R "${DEPLOY_USER}:${DEPLOY_USER}" "${APP_ROOT}"
fi

SUDOERS_FILE="/etc/sudoers.d/${DEPLOY_USER}-appfood"
cat > "${SUDOERS_FILE}" <<EOF
${DEPLOY_USER} ALL=(root) NOPASSWD: /usr/sbin/nginx -t, /usr/bin/nginx -t, /bin/systemctl reload nginx, /usr/bin/systemctl reload nginx, /bin/systemctl restart nginx, /usr/bin/systemctl restart nginx
EOF
chmod 440 "${SUDOERS_FILE}"

echo "Deploy user '${DEPLOY_USER}' is ready."
echo "Allowed sudo commands:"
echo "  - nginx -t"
echo "  - systemctl reload nginx"
echo "  - systemctl restart nginx"

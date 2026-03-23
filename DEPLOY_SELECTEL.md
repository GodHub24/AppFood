# AppFood Secure Deploy on Selectel (Nginx + Docker + HTTPS)

This runbook is tailored for the current repository state:
- MAUI client stays on user devices.
- Only `ServerFood` API is deployed to the Linux host.
- API database is encrypted SQLite (SQLCipher key from secrets file).
- TLS termination and edge hardening are handled by `nginx`.

For Russian step-by-step host + CI/CD operations, see:
- `DEPLOY_SELECTEL_CICD_RU.md`

## 0) Critical notes

1. Use Ubuntu package manager `apt` (not `dnf`).
2. Production is fail-closed for secrets and will not start if they are not file-based.
3. Required production secrets:
   - `APPFOOD_JWT_KEYRING_JSON_FILE`
   - `APPFOOD_DB_ENCRYPTION_KEY_FILE`
   - `GIGACHAT_API_KEY_FILE`
4. Reverse-proxy trust is strict in production:
   - configure `APPFOOD_TRUSTED_PROXY_*` correctly.

## 1) Prepare VM (Ubuntu 22.04+)

```bash
ssh root@<SERVER_IP>
apt update && apt upgrade -y
apt install -y ca-certificates curl gnupg git nginx certbot python3-certbot-nginx ufw
```

Install Docker:

```bash
install -m 0755 -d /etc/apt/keyrings
curl -fsSL https://download.docker.com/linux/ubuntu/gpg | gpg --dearmor -o /etc/apt/keyrings/docker.gpg
chmod a+r /etc/apt/keyrings/docker.gpg
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.gpg] https://download.docker.com/linux/ubuntu \
$(. /etc/os-release && echo $VERSION_CODENAME) stable" | tee /etc/apt/sources.list.d/docker.list > /dev/null
apt update
apt install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
systemctl enable --now docker
```

Firewall:

```bash
ufw allow OpenSSH
ufw allow 80/tcp
ufw allow 443/tcp
ufw --force enable
```

Alternative: after cloning the repo, run `bash deploy/scripts/bootstrap-selectel.sh` as root.

## 2) Clone repository

```bash
mkdir -p /opt && cd /opt
git clone <YOUR_REPO_URL> appfood
cd /opt/appfood
```

## 3) Create production secret files

```bash
mkdir -p /opt/appfood/deploy/secrets
cp /opt/appfood/deploy/secrets/appfood_jwt_keyring.example.json /opt/appfood/deploy/secrets/appfood_jwt_keyring.json
cp /opt/appfood/deploy/secrets/appfood_db_encryption_key.example.txt /opt/appfood/deploy/secrets/appfood_db_encryption_key.txt
cp /opt/appfood/deploy/secrets/gigachat_api_key.example.txt /opt/appfood/deploy/secrets/gigachat_api_key.txt

chmod 600 /opt/appfood/deploy/secrets/appfood_jwt_keyring.json
chmod 600 /opt/appfood/deploy/secrets/appfood_db_encryption_key.txt
chmod 600 /opt/appfood/deploy/secrets/gigachat_api_key.txt
```

Fill real values:
- JWT key ring JSON with active and previous key IDs.
- SQLCipher key (32+ characters).
- GigaChat API key.

## 4) Configure environment

```bash
cp /opt/appfood/deploy/.env.prod.example /opt/appfood/deploy/.env.prod
```

Edit `/opt/appfood/deploy/.env.prod`:
- `APPFOOD_ALLOWED_HOSTS=api.<domain>;www.api.<domain>`
- `APPFOOD_CORS_ORIGIN_1=https://<client-domain>`
- `APPFOOD_CORS_ORIGIN_2=https://www.<client-domain>`
- trusted proxies (`APPFOOD_TRUSTED_PROXY_1/2/3`).

## 5) Deploy API container (baseline production)

```bash
cd /opt/appfood
bash deploy/scripts/deploy-prod.sh
```

The script runs `deploy/scripts/preflight-prod.sh` automatically before container start.

Health check:

```bash
curl -fsS http://127.0.0.1:5032/healthz
```

## 6) Configure Nginx

```bash
cp /opt/appfood/deploy/nginx/appfood-api.conf /etc/nginx/sites-available/appfood-api
ln -sf /etc/nginx/sites-available/appfood-api /etc/nginx/sites-enabled/appfood-api
rm -f /etc/nginx/sites-enabled/default
nginx -t
systemctl restart nginx
```

Update in config:
- `server_name`
- certificate paths.

## 7) DNS + HTTPS certificates (Let's Encrypt)

Create DNS `A` records for:
- `api.<domain>`
- `www.api.<domain>`

Issue certificate:

```bash
certbot --nginx -d api.<domain> -d www.api.<domain>
```

Renewal dry-run:

```bash
certbot renew --dry-run
```

## 8) Deploy updates

```bash
cd /opt/appfood
git pull
bash deploy/scripts/deploy-prod.sh
nginx -t && systemctl reload nginx
```

## 9) Secret rotation

Rotate JWT key ring:

```bash
bash deploy/scripts/rotate-jwt-keyring.sh /path/to/new-jwt-keyring.json
```

Rotate GigaChat key:

```bash
bash deploy/scripts/rotate-gigachat-key.sh /path/to/new-gigachat-key.txt
```

Rotate SQLCipher DB key:

```bash
bash deploy/scripts/rotate-db-key.sh /path/to/new-db-key.txt prod
```

## 10) Read-heavy profile (3 replicas, still SQLite-limited)

```bash
cd /opt/appfood
bash deploy/scripts/deploy-highload.sh
```

Replica health checks:

```bash
curl -fsS http://127.0.0.1:5101/healthz
curl -fsS http://127.0.0.1:5102/healthz
curl -fsS http://127.0.0.1:5103/healthz
```

Use Nginx highload config:
- `/opt/appfood/deploy/nginx/appfood-api-highload.conf`

Important limitation:
- read throughput improves;
- write-heavy traffic remains bounded by SQLite single-writer semantics.

## 11) Better architecture for heavy production load

For real high-write scaling, move DB to managed PostgreSQL and keep Nginx + Docker API replicas.
This repository currently ships with SQLCipher SQLite runtime by default; DB migration should be executed as a dedicated change set.

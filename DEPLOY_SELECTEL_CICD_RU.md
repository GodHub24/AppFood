# AppFood: Выкладка на Selectel + CI/CD (Nginx, Docker, TLS)

Документ описывает полный путь:
- как поднять сервер на Ubuntu;
- какие системные сервисы за что отвечают;
- как настроить автоматический деплой из GitHub Actions;
- как пользоваться этим в ежедневной работе.

## 1) Какие сервисы за что отвечают

1. `docker.service`
   - запускает контейнеры API (`appfood-api`).
2. `nginx.service`
   - reverse proxy, TLS termination, security headers, rate limits на edge.
3. `certbot.timer`
   - автообновление TLS сертификатов Let's Encrypt.
4. `appfood-api` (Docker container)
   - ваш ASP.NET Core API (`ServerFood`), запускается через `deploy-prod.sh`.

Проверки статуса:

```bash
systemctl status docker --no-pager
systemctl status nginx --no-pager
systemctl status certbot.timer --no-pager
docker ps
```

## 2) One-time подготовка сервера

Подключитесь по SSH под `root`:

```bash
ssh root@<SERVER_IP>
```

Клонируйте репозиторий:

```bash
mkdir -p /opt
cd /opt
git clone <YOUR_REPO_URL> appfood
cd /opt/appfood
```

Запустите bootstrap:

```bash
sudo bash deploy/scripts/bootstrap-selectel.sh
```

Подготовьте секреты:

```bash
mkdir -p deploy/secrets
cp deploy/secrets/appfood_jwt_keyring.example.json deploy/secrets/appfood_jwt_keyring.json
cp deploy/secrets/appfood_db_encryption_key.example.txt deploy/secrets/appfood_db_encryption_key.txt
cp deploy/secrets/gigachat_api_key.example.txt deploy/secrets/gigachat_api_key.txt
chmod 600 deploy/secrets/appfood_jwt_keyring.json deploy/secrets/appfood_db_encryption_key.txt deploy/secrets/gigachat_api_key.txt
```

Настройте env:

```bash
cp deploy/.env.prod.example deploy/.env.prod
```

Заполните в `deploy/.env.prod`:
- `APPFOOD_ALLOWED_HOSTS`
- `APPFOOD_CORS_ORIGIN_1`
- `APPFOOD_CORS_ORIGIN_2`
- `APPFOOD_TRUSTED_PROXY_1/2/3`

Первый деплой:

```bash
bash deploy/scripts/deploy-prod.sh
```

## 3) Настройка Nginx и TLS

Подключите конфиг:

```bash
sudo cp deploy/nginx/appfood-api.conf /etc/nginx/sites-available/appfood-api
sudo ln -sf /etc/nginx/sites-available/appfood-api /etc/nginx/sites-enabled/appfood-api
sudo rm -f /etc/nginx/sites-enabled/default
sudo nginx -t
sudo systemctl restart nginx
```

Выпуск сертификата:

```bash
sudo certbot --nginx -d api.<your-domain> -d www.api.<your-domain>
sudo certbot renew --dry-run
```

## 4) Подготовка CI/CD (GitHub Actions -> сервер)

### 4.1 Создайте SSH ключ для CI

На вашей локальной машине:

```bash
ssh-keygen -t ed25519 -f ./appfood-cicd-key -C "appfood-cicd"
```

### 4.2 Создайте deploy-пользователя на сервере

Скопируйте `appfood-cicd-key.pub` на сервер и выполните:

```bash
sudo bash /opt/appfood/deploy/scripts/setup-cicd-user.sh /path/to/appfood-cicd-key.pub appfood-deploy
```

### 4.3 Добавьте secrets в GitHub repository

Workflow: `.github/workflows/deploy-selectel.yml`

Нужные `Repository secrets`:
1. `SELECTEL_HOST` — IP/host сервера.
2. `SELECTEL_USER` — `appfood-deploy`.
3. `SELECTEL_SSH_PRIVATE_KEY` — содержимое `appfood-cicd-key` (приватный).
4. `SELECTEL_HOST_FINGERPRINT` — fingerprint SSH host key (формат `SHA256:...`).
5. `SELECTEL_REPO_URL` — URL репозитория для `git clone` на сервере.

Как получить fingerprint на сервере:

```bash
ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub -E sha256
```

Если репозиторий приватный, серверу нужен доступ к GitHub:

```bash
ssh-keygen -t ed25519 -f ~/.ssh/appfood-repo-deploy -C "appfood-repo-deploy"
cat ~/.ssh/appfood-repo-deploy.pub
```

Добавьте этот public key в `Repository -> Settings -> Deploy keys` (Read-only),
а в `~/.ssh/config` на сервере укажите использование этого ключа для `github.com`.

### 4.4 Как работает workflow

1. Job `verify-server`:
   - restore/build/test `ServerFood`;
   - vulnerability audit.
2. Job `deploy`:
   - SSH на сервер;
   - `git fetch/checkout/pull`;
   - `bash deploy/scripts/deploy-prod.sh`;
   - `nginx -t` и reload.

## 5) Как пользоваться каждый день

### Автодеплой

1. Мержите изменения в `main`.
2. GitHub Action `Deploy Selectel Production` запускается автоматически.
3. Проверяйте логи workflow и `/healthz`.

### Ручной деплой

1. Откройте GitHub Actions -> `Deploy Selectel Production`.
2. Нажмите `Run workflow`.
3. Укажите ветку (по умолчанию `main`).

### Ручной fallback по SSH

```bash
ssh appfood-deploy@<SERVER_IP>
cd /opt/appfood
git pull --ff-only
bash deploy/scripts/deploy-prod.sh
sudo nginx -t
sudo systemctl reload nginx
```

## 6) Обновление приложения в production

Стандартный цикл:

```bash
git pull
bash deploy/scripts/deploy-prod.sh
sudo nginx -t && sudo systemctl reload nginx
```

## 7) Ротация ключей

JWT key ring:

```bash
bash deploy/scripts/rotate-jwt-keyring.sh /path/to/new-jwt-keyring.json
```

GigaChat key:

```bash
bash deploy/scripts/rotate-gigachat-key.sh /path/to/new-gigachat-key.txt
```

DB key (SQLCipher):

```bash
bash deploy/scripts/rotate-db-key.sh /path/to/new-db-key.txt prod
```

# AppFood Security Audit Report (2026-03-23)

## 1) Scope and method

- Scope: `AppFood` (MAUI client), `ServerFood` (ASP.NET Core API), SQLCipher/SQLite, GigaChat integration, deploy stack (`Docker + Nginx + TLS`).
- Method: threat modeling (STRIDE), code review, SAST/SCA checks, build and runtime verification.

## 2) What was found and fixed

### 2.1 Critical/high risks addressed

1. Secret handling and rotation in production.
   - Enforced fail-closed production secret policy (`*_FILE` or secrets dir).
   - Added rotation scripts for JWT key ring, GigaChat key, and SQLCipher DB key.

2. Token and session security.
   - JWT key-ring support (`kid`, active key selection, hot reload).
   - Refresh-token rotation, replay detection, and active-session revocation.

3. Data-at-rest protection for API storage.
   - SQLCipher runtime enabled for SQLite.
   - Startup bootstrap supports encrypted open, rekey, and controlled plaintext migration.

4. Auth abuse resistance.
   - PBKDF2-SHA512 password hashing with per-password random salt and strong iteration count.
   - Login lockout and endpoint-level rate limiting.

### 2.2 Medium risks addressed

1. Reverse-proxy trust and transport hardening.
   - strict forwarded-header trust model.
   - HTTPS enforcement + HSTS and security headers.

2. AI integration risk.
   - sanitized prompt/input handling.
   - bounded timeout/retry and fail-safe response handling.

3. Deployment hardening.
   - production and highload Docker profiles updated and aligned with current SQLCipher design.
   - fixed `rotate-db-key.sh` health-check loop bug.

4. Mobile release supply chain.
   - signed Android APK/AAB build script.
   - GitHub workflow for artifact build and optional Google Play upload.

## 3) Supply-chain and quality guardrails

- Added/updated:
  - `.github/workflows/security.yml` (server build/test + SCA + CodeQL + AppFood SCA)
  - `.github/workflows/android-release.yml` (signed APK/AAB + optional Play upload)
  - `.github/dependabot.yml` (weekly NuGet + GitHub Actions updates)
  - `scripts/security-check.ps1` (restore/build/tests + vulnerability/outdated audits)

## 4) Verification evidence

Executed successfully on 2026-03-23:

1. Build checks
   - `dotnet build ServerFood\ServerFood.csproj -c Release --no-restore` -> success, 0 warnings, 0 errors.
   - `dotnet build AppFood\AppFood.csproj -f net10.0-windows10.0.19041.0 --no-restore` -> success, 0 warnings, 0 errors.

2. Tests
   - `dotnet test ServerFood.Tests\ServerFood.Tests.csproj -c Release --no-restore` -> passed 26/26.

3. Security checks
   - `powershell -ExecutionPolicy Bypass -File scripts\security-check.ps1` -> completed.
   - NuGet vulnerability audit:
     - `ServerFood`: no vulnerable packages.
     - `AppFood`: no vulnerable packages.

## 5) Key files changed in this cycle

- Security core:
  - `scripts/security-check.ps1`
  - `SECURITY_THREAT_MODEL.md`
  - `SECURITY_AUDIT_REPORT.md`

- Deploy/runtime hardening:
  - `DEPLOY_SELECTEL.md`
  - `DEPLOY_SELECTEL_CICD_RU.md`
  - `deploy/.env.prod.example`
  - `deploy/docker/docker-compose.prod.yml`
  - `deploy/docker/docker-compose.highload.yml`
  - `deploy/scripts/bootstrap-selectel.sh`
  - `deploy/scripts/setup-cicd-user.sh`
  - `deploy/scripts/preflight-prod.sh`
  - `deploy/scripts/deploy-prod.sh`
  - `deploy/scripts/deploy-highload.sh`
  - `deploy/scripts/rotate-db-key.sh`
  - `deploy/secrets/appfood_db_connection_string.example.txt` (removed)

- Mobile release and CI:
  - `scripts/android-release.ps1`
  - `ANDROID_RELEASE_PLAY.md`
  - `.github/workflows/android-release.yml`
  - `.github/workflows/security.yml`
  - `.github/workflows/deploy-selectel.yml`
  - `.github/dependabot.yml`
  - `.gitignore`

## 6) Residual risks (honest)

1. Large MAUI transitive dependency backlog remains (no known critical/high vulnerabilities at audit time).
2. Full analyzer backlog still requires phased closure across all target platforms.
3. SQLite write throughput remains a bottleneck for true high-write horizontal scaling.
4. File-based secret storage is secure, but enterprise governance is still below Vault/KMS/HSM level.

## 7) Practical reduction plan

1. Keep weekly dependency updates via Dependabot and merge low-risk patch PRs continuously.
2. Reserve regular warning-burn-down windows (security/reliability categories first).
3. Keep single-replica mode for write-heavy production traffic until DB migration.
4. Plan migration to managed secret platform (Vault/KMS/HSM) with auditable rotation policy.

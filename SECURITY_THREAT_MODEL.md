# AppFood Threat Model (2026-03-23)

## 1) Scope

- `AppFood` MAUI client.
- `ServerFood` ASP.NET Core API.
- SQLite with SQLCipher encryption for API storage.
- AI integration (`GigaChat`).
- Deployment stack (`Docker`, `Nginx`, TLS).

## 2) Assets

- User credentials and password hashes.
- Access and refresh tokens.
- JWT signing key ring.
- GigaChat API key.
- SQLCipher database key.
- User profile data (including health-related fields).
- Security and audit logs.

## 3) Trust boundaries

1. Client device boundary (UI input, SecureStorage).
2. Client -> API network boundary.
3. API -> AI provider boundary.
4. API process boundary (runtime secret material, auth context).
5. Data boundary (encrypted DB file, logs, key files).

## 4) Main attack channels

- Credential stuffing and brute-force login.
- Refresh-token theft and replay.
- Broken object authorization by user-id tampering.
- Injection through DTO/query/prompt input.
- SSRF attempts via user-controlled URLs.
- Secret/PII leakage via logs or error payloads.
- Dependency/supply-chain compromise.
- Forwarded-header spoofing behind reverse proxy.

## 5) STRIDE summary

| STRIDE | Threat | Controls |
|---|---|---|
| Spoofing | Password guessing, token forgery | PBKDF2 (salted), lockout, rate limiting, JWT key ring validation |
| Tampering | Request/body/ID manipulation | DTO validation, ownership checks, sanitization and bounded inputs |
| Repudiation | Missing traceability | Structured `SecurityEvent` logs |
| Information disclosure | Secret/PII exposure | file-based secret provider, protected sensitive fields, safe error payloads |
| DoS | Flooding, oversized requests | endpoint rate limits, request size limits, timeout and retry bounds |
| Elevation of privilege | Unauthorized data access | least-privilege auth, explicit `[Authorize]`, per-user token checks |

## 6) Current controls

- Secret handling:
  - `ISecretProvider` with `*_FILE` and `APPFOOD_SECRETS_DIR`.
  - production fail-closed (`Secrets:RequireExternalProvider=true`).
- Token/session security:
  - JWT key ring (`kid`, active key, live reload).
  - refresh token rotation/revocation + replay detection.
- Password and auth hardening:
  - PBKDF2-SHA512 with high iteration count + per-user random salt.
  - login lockout and auth-specific rate limit policy.
- Data at rest:
  - SQLCipher bootstrap (encrypted open/rekey/plaintext migration path).
- API hardening:
  - strict input bounds, CORS allowlist, security headers, reverse-proxy trust policy.
- MAUI client hardening:
  - tokens stored in `SecureStorage`.
  - unsafe URL normalization/denial for external image/content references.
- AI hardening:
  - prompt/input normalization, response sanitization, timeout/retry/fail-safe behavior.
- Supply-chain guardrails:
  - CI security workflow with SCA and CodeQL.
  - Dependabot weekly updates.

## 7) Residual risks and mitigation plan

1. MAUI transitive dependency debt remains large.
   - Mitigation: weekly Dependabot + AppFood SCA workflow; staged update windows.
2. Analyzer backlog outside security-critical rules may still exist on full platform matrix.
   - Mitigation: keep security analyzers as errors; close remaining warnings in batches.
3. SQLite write concurrency is still a scaling limit under heavy write traffic.
   - Mitigation: use single-replica baseline for write-heavy workloads; use 3-replica profile only for read-heavy traffic.
4. File-based secrets are secure, but enterprise governance is weaker than Vault/KMS/HSM.
   - Mitigation: migrate to managed secret platform with policy and audit integration.

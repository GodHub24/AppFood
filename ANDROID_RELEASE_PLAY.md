# Android APK/AAB and Google Play Release Plan

This document covers:
- local signed APK/AAB build for users and testing;
- Google Play Internal Testing upload;
- production Play release path.

## 1) One-time prerequisites

1. Create Android keystore:

```bash
keytool -genkeypair -v -keystore appfood-release.keystore -alias appfood-release -keyalg RSA -keysize 2048 -validity 10000
```

2. Keep keystore and passwords outside the repository.
3. Set local environment variables (or `_FILE` variants):
   - `APPFOOD_ANDROID_KEYSTORE_PATH`
   - `APPFOOD_ANDROID_KEYSTORE_PASSWORD`
   - `APPFOOD_ANDROID_KEY_ALIAS`
   - `APPFOOD_ANDROID_KEY_PASSWORD`

## 2) Local signed build (APK + AAB)

Run:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/android-release.ps1 -BuildApk -BuildAab
```

Artifacts:
- `artifacts/android/apk` -> signed APK for direct installation/testing.
- `artifacts/android/aab` -> signed AAB for Google Play.

## 3) Upload to users directly (outside Play)

1. Use APK from `artifacts/android/apk`.
2. Share via your secure channel (MDM, private portal, direct QA distribution).
3. Bump app version before each new build to avoid install conflicts.

## 4) Google Play Internal Testing

1. Create app in Play Console with package id `com.companyname.appfood`.
2. Go to `Testing -> Internal testing`.
3. Upload AAB from `artifacts/android/aab`.
4. Add tester emails/groups.
5. Publish internal release.

## 5) CI/CD automated Android release

Workflow:
- `.github/workflows/android-release.yml`

Required GitHub secrets:
- `ANDROID_KEYSTORE_BASE64` (base64 of keystore file)
- `ANDROID_KEYSTORE_PASSWORD`
- `ANDROID_KEY_ALIAS`
- `ANDROID_KEY_PASSWORD`
- `PLAY_SERVICE_ACCOUNT_JSON` (for Play API upload)

Run:
1. Open GitHub Actions -> `Android Release`.
2. Start `workflow_dispatch`.
3. Choose:
   - `publish_to_play=false`: build artifacts only.
   - `publish_to_play=true`: upload AAB to selected Play track.

## 6) Recommended release flow

1. Build and smoke test signed APK locally.
2. Upload AAB to Internal Testing.
3. Validate telemetry/crash-free and API compatibility.
4. Promote to Closed/Open testing.
5. Promote to Production.

## 7) Security checklist for mobile release

1. Never commit keystore/passwords/service account JSON to git.
2. Rotate signing and Play API credentials by policy.
3. Keep MAUI and Android dependencies updated on schedule.
4. Run `scripts/security-check.ps1` before every release.
5. Keep API base URL on HTTPS in non-debug builds.


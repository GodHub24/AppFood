param(
    [string]$Configuration = "Release",
    [string]$OutputRoot = "artifacts/android",
    [switch]$BuildApk,
    [switch]$BuildAab
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not $BuildApk -and -not $BuildAab) {
    $BuildApk = $true
    $BuildAab = $true
}

function Resolve-SecretValue {
    param(
        [Parameter(Mandatory = $true)][string]$Name
    )

    $direct = [Environment]::GetEnvironmentVariable($Name)
    if (-not [string]::IsNullOrWhiteSpace($direct)) {
        return $direct.Trim()
    }

    $fileVar = [Environment]::GetEnvironmentVariable("${Name}_FILE")
    if (-not [string]::IsNullOrWhiteSpace($fileVar)) {
        if (-not (Test-Path $fileVar)) {
            throw "Secret file '$fileVar' for '$Name' does not exist."
        }

        $content = Get-Content -Path $fileVar -Raw
        if ([string]::IsNullOrWhiteSpace($content)) {
            throw "Secret file '$fileVar' for '$Name' is empty."
        }

        return $content.Trim()
    }

    return $null
}

$keystorePath = Resolve-SecretValue -Name "APPFOOD_ANDROID_KEYSTORE_PATH"
$storePass = Resolve-SecretValue -Name "APPFOOD_ANDROID_KEYSTORE_PASSWORD"
$keyAlias = Resolve-SecretValue -Name "APPFOOD_ANDROID_KEY_ALIAS"
$keyPass = Resolve-SecretValue -Name "APPFOOD_ANDROID_KEY_PASSWORD"

if ([string]::IsNullOrWhiteSpace($keystorePath)) { throw "Missing APPFOOD_ANDROID_KEYSTORE_PATH (or _FILE)." }
if (-not (Test-Path $keystorePath)) { throw "Keystore file '$keystorePath' not found." }
if ([string]::IsNullOrWhiteSpace($storePass)) { throw "Missing APPFOOD_ANDROID_KEYSTORE_PASSWORD (or _FILE)." }
if ([string]::IsNullOrWhiteSpace($keyAlias)) { throw "Missing APPFOOD_ANDROID_KEY_ALIAS (or _FILE)." }
if ([string]::IsNullOrWhiteSpace($keyPass)) { throw "Missing APPFOOD_ANDROID_KEY_PASSWORD (or _FILE)." }

$env:DOTNET_CLI_HOME = Join-Path $root ".dotnet-home"
$env:NUGET_PACKAGES = Join-Path $root ".dotnet-home\packages"
$env:APPDATA = Join-Path $root ".dotnet-home\appdata"
New-Item -ItemType Directory -Force -Path (Join-Path $env:APPDATA "NuGet") | Out-Null
Copy-Item (Join-Path $root "NuGet.Config") (Join-Path $env:APPDATA "NuGet\NuGet.Config") -Force

$androidProject = Join-Path $root "AppFood\AppFood.csproj"
$framework = "net10.0-android"
$publishBaseArgs = @(
    "publish", $androidProject,
    "-c", $Configuration,
    "-f", $framework,
    "-p:AndroidKeyStore=true",
    "-p:AndroidSigningKeyStore=$keystorePath",
    "-p:AndroidSigningStorePass=$storePass",
    "-p:AndroidSigningKeyAlias=$keyAlias",
    "-p:AndroidSigningKeyPass=$keyPass"
)

if ($BuildApk) {
    $apkOut = Join-Path $root "$OutputRoot/apk"
    New-Item -ItemType Directory -Force -Path $apkOut | Out-Null
    & dotnet @publishBaseArgs "-p:AndroidPackageFormats=apk" "-o" $apkOut
    if ($LASTEXITCODE -ne 0) { throw "APK build failed." }
}

if ($BuildAab) {
    $aabOut = Join-Path $root "$OutputRoot/aab"
    New-Item -ItemType Directory -Force -Path $aabOut | Out-Null
    & dotnet @publishBaseArgs "-p:AndroidPackageFormats=aab" "-o" $aabOut
    if ($LASTEXITCODE -ne 0) { throw "AAB build failed." }
}

Write-Host "Android release build complete."
Write-Host "Output: $(Join-Path $root $OutputRoot)"

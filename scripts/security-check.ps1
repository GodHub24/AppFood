param(
    [switch]$SkipAppBuild,
    [switch]$SkipOutdated
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$env:DOTNET_CLI_HOME = Join-Path $root ".dotnet-home"
$env:NUGET_PACKAGES = Join-Path $root ".dotnet-home\packages"
$env:APPDATA = Join-Path $root ".dotnet-home\appdata"

New-Item -ItemType Directory -Force -Path (Join-Path $env:APPDATA "NuGet") | Out-Null
Copy-Item (Join-Path $root "NuGet.Config") (Join-Path $env:APPDATA "NuGet\NuGet.Config") -Force

function Invoke-Step {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][scriptblock]$Action,
        [int]$RetryCount = 1
    )

    Write-Host "== $Name =="

    for ($attempt = 1; $attempt -le $RetryCount; $attempt++) {
        & $Action
        if ($LASTEXITCODE -eq 0) {
            return
        }

        if ($attempt -lt $RetryCount) {
            Write-Warning "Step '$Name' failed (attempt $attempt/$RetryCount). Retrying..."
            Start-Sleep -Seconds (2 * $attempt)
        }
    }

    throw "Step '$Name' failed after $RetryCount attempt(s)."
}

Invoke-Step -Name "Restore ServerFood" -RetryCount 2 -Action {
    dotnet restore ServerFood\ServerFood.csproj --configfile NuGet.Config
}

Invoke-Step -Name "Restore ServerFood.Tests" -RetryCount 2 -Action {
    dotnet restore ServerFood.Tests\ServerFood.Tests.csproj --configfile NuGet.Config
}

Invoke-Step -Name "Build ServerFood" -Action {
    dotnet build ServerFood\ServerFood.csproj -c Release --no-restore
}

if (-not $SkipAppBuild) {
    Invoke-Step -Name "Restore AppFood" -RetryCount 2 -Action {
        dotnet restore AppFood\AppFood.csproj --configfile NuGet.Config
    }

    Invoke-Step -Name "Build AppFood (Windows target)" -Action {
        dotnet build AppFood\AppFood.csproj -f net10.0-windows10.0.19041.0 --no-restore
    }
}

Invoke-Step -Name "Run ServerFood.Tests" -Action {
    dotnet test ServerFood.Tests\ServerFood.Tests.csproj -c Release --no-restore
}

Invoke-Step -Name "NuGet Vulnerability Audit (ServerFood)" -RetryCount 3 -Action {
    dotnet list ServerFood\ServerFood.csproj package --vulnerable --include-transitive
}

Invoke-Step -Name "NuGet Vulnerability Audit (AppFood)" -RetryCount 3 -Action {
    dotnet list AppFood\AppFood.csproj package --vulnerable --include-transitive
}

if (-not $SkipOutdated) {
    Invoke-Step -Name "NuGet Outdated Report (ServerFood)" -RetryCount 3 -Action {
        dotnet list ServerFood\ServerFood.csproj package --outdated --include-transitive
    }

    Invoke-Step -Name "NuGet Outdated Report (AppFood)" -RetryCount 3 -Action {
        dotnet list AppFood\AppFood.csproj package --outdated --include-transitive
    }
}

Write-Host "== Security check completed =="

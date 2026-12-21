# Поднимает debug-compose с версией из git.
# Запуск из корня: .\compose-debug.cmd
# Или напрямую: powershell -ExecutionPolicy Bypass -File scripts/compose-debug.ps1

param(
    [string]$EnvFile = "debug.env"
)

$ErrorActionPreference = "Stop"

$repo = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

Push-Location $repo

try {
    if (-not (Test-Path $EnvFile)) {
        throw "Не найден ${EnvFile}. Скопируйте debug.env.example в debug.env и заполните значения."
    }

    $env:APP_VERSION = (& (Join-Path $PSScriptRoot "get-version.ps1")).Trim()
    Write-Host "Project version: $env:APP_VERSION"

    docker compose --env-file $EnvFile -f docker-compose.debug.yml up -d --build --force-recreate --remove-orphans
    if ($LASTEXITCODE -ne 0) {
        throw "docker compose завершился с кодом $LASTEXITCODE"
    }
}
finally {
    Pop-Location
}

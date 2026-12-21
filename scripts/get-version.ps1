# Единственный расчёт версии проекта из git-истории.
# Используется MSBuild (Directory.Build.targets), deploy-fly.ps1 и CI.
#
# Правила (major зафиксирован и меняется вручную только в релизе/смене движка):
#   feat!  (любой тег с !)  -> minor += 10, patch сбрасывается в 0
#   feat                    -> minor += 1,  patch сбрасывается в 0
#   fix, perf, refactor,
#   revert, migration       -> patch += 1 (после последнего feat/feat!)
#   docs, readme, test,
#   chore, ci, build,
#   style, temp             -> версию не меняют
#   без префикса / старые   -> игнорируются
# Ветка не master получает суффикс -dev.

param(
    [int]$Major = 0
)

$ErrorActionPreference = "Stop"

Push-Location (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

try {
    $subjects = @(git log --no-merges --format=%s HEAD)
    if ($LASTEXITCODE -ne 0 -or $subjects.Count -eq 0) {
        throw "Не удалось прочитать git-историю для расчёта версии"
    }

    $minor = 0
    $patch = 0
    $patchOpen = $true

    foreach ($subject in $subjects) {
        if ($subject -notmatch '^(?<type>[a-zA-Z]+)(?:\([^)]*\))?(?<bang>!)?:\s*') {
            continue
        }

        $type = $Matches["type"].ToLowerInvariant()
        $breaking = $Matches["bang"] -eq "!"

        if ($breaking) {
            $minor += 10
            $patchOpen = $false
        }
        elseif ($type -eq "feat") {
            $minor += 1
            $patchOpen = $false
        }
        elseif ($patchOpen -and $type -in @("fix", "perf", "refactor", "revert", "migration")) {
            $patch += 1
        }
    }

    $branch = if ($env:GITHUB_REF_NAME) {
        $env:GITHUB_REF_NAME
    }
    else {
        (git rev-parse --abbrev-ref HEAD).Trim()
    }

    $suffix = if ($branch -eq "master") { "" } else { "-dev" }

    Write-Output "$Major.$minor.$patch$suffix"
}
finally {
    Pop-Location
}

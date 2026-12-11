$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$port = 5049
$url = "http://localhost:$port/skins-demo.html"
$listener = Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue

if (-not $listener) {
    Start-Process -FilePath "dotnet" `
        -ArgumentList @("run", "--project", "MyaKBiplane.Client", "--no-launch-profile", "--urls", "http://localhost:$port") `
        -WorkingDirectory $root
}

$ready = $false
for ($i = 0; $i -lt 90; $i++) {
    try {
        $response = Invoke-WebRequest -UseBasicParsing $url -TimeoutSec 2
        if ($response.StatusCode -eq 200) {
            $ready = $true
            break
        }
    }
    catch {
        Start-Sleep -Milliseconds 1000
    }
}

Start-Process $url

if (-not $ready) {
    Write-Host "The client did not answer yet. Check the dotnet window, then open $url"
    Read-Host "Press Enter to close"
}

# Starts the ASP.NET Core server and Blazor WASM dev server for access from other devices on the LAN.
# Use http://<LAN-IP>:5049 on the phone; short room codes go through the server on port 5179.

$ErrorActionPreference = "Stop"

$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:AllowedHosts = "*"

$addresses = Get-NetIPAddress -AddressFamily IPv4 | Where-Object {
    $_.IPAddress -ne "127.0.0.1" -and $_.PrefixOrigin -ne "WellKnown"
}
$dhcp = $addresses | Where-Object { $_.PrefixOrigin -eq "Dhcp" } | Select-Object -First 1
$lanIp = if ($dhcp) { $dhcp.IPAddress }
         elseif ($addresses) { $addresses[0].IPAddress }
         else { "<LAN-IP>" }

Write-Host "Client LAN URL: http://$($lanIp):5049"
Write-Host "Server LAN URL: http://$($lanIp):5179"
Write-Host "If the phone cannot connect, allow the ports in Windows Firewall:"
Write-Host "New-NetFirewallRule -DisplayName 'MyaK dev' -Direction Inbound -LocalPort 5049,5179 -Protocol TCP -Action Allow"
Write-Host ""

$server = Start-Process -FilePath "dotnet" `
    -ArgumentList "run", "--project", "MyaKBiplane.Server", "--no-launch-profile", "--urls", "http://0.0.0.0:5179" `
    -PassThru -WindowStyle Hidden

try {
    dotnet run --project MyaKBiplane.Client --no-launch-profile --urls "http://0.0.0.0:5049"
}
finally {
    if ($server -and -not $server.HasExited) {
        & taskkill.exe /PID $server.Id /T /F 2>$null | Out-Null
    }
}

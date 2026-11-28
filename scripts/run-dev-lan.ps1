# Starts the Blazor WASM dev server for access from other devices on the LAN.
# Use http://<LAN-IP>:5049 on the phone, not pc_name and not ports 80/5081.

$ErrorActionPreference = "Stop"

$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ASPNETCORE_ALLOWED_HOSTS = "*"

$addresses = Get-NetIPAddress -AddressFamily IPv4 | Where-Object {
    $_.IPAddress -ne "127.0.0.1" -and $_.PrefixOrigin -ne "WellKnown"
}
$dhcp = $addresses | Where-Object { $_.PrefixOrigin -eq "Dhcp" } | Select-Object -First 1
$lanIp = if ($dhcp) { $dhcp.IPAddress }
         elseif ($addresses) { $addresses[0].IPAddress }
         else { "<LAN-IP>" }

Write-Host "LAN URL: http://$($lanIp):5049"
Write-Host "If the phone cannot open it, allow the port in Windows Firewall:"
Write-Host "New-NetFirewallRule -DisplayName 'MyaK dev 5049' -Direction Inbound -LocalPort 5049 -Protocol TCP -Action Allow"
Write-Host ""

dotnet run --project MyaKBiplane.Client --no-launch-profile --urls "http://0.0.0.0:5049"

using System.Net.NetworkInformation;

namespace Twp.App;

/// <summary>
/// "Online" = at least one non-loopback, non-tunnel adapter is up and has a default gateway.
/// NetworkInterface.GetIsNetworkAvailable() alone stays true with always-up virtual adapters
/// (WSL/Hyper-V/Docker vEthernet), so switching Wi-Fi off would not look like "offline".
/// </summary>
public static class NetworkStatus
{
    public static bool IsOnline()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var gateways = ni.GetIPProperties().GatewayAddresses;
                if (gateways.Any(g => g.Address is { } a && !a.Equals(System.Net.IPAddress.Any) && !a.Equals(System.Net.IPAddress.IPv6Any)))
                    return true;
            }
            return false;
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException)
        {
            // Gateway info is not available everywhere (e.g. Android): fall back to the OS flag.
            try { return NetworkInterface.GetIsNetworkAvailable(); }
            catch (Exception) { return true; }
        }
    }
}

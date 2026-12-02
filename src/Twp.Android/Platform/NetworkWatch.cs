using Android.Content;
using Android.Net;

namespace Twp.Android.Platform;

/// <summary>
/// 0.3.4 (owner's notes 0.3.2-dev пп. 6, 13, 19): every connection to Telegram was cut at once every few minutes on a
/// steady Wi-Fi — the log now says when Android's default network changes (Wi-Fi / mobile, metered, validated, VPN), so
/// a cut can be matched with it; and a change of "metered" lets the background download look again at once.
/// </summary>
internal sealed class NetworkWatch : ConnectivityManager.NetworkCallback
{
    private readonly Action _changed;
    private string _last = "";

    private NetworkWatch(Action changed) => _changed = changed;

    public static void Start(Context context, Action changed)
    {
        try
        {
            if (context.GetSystemService(Context.ConnectivityService) is ConnectivityManager cm)
                cm.RegisterDefaultNetworkCallback(new NetworkWatch(changed));
        }
        catch (Java.Lang.Exception ex) { Twp.Core.AppLog.Warn($"Network changes not watched ({ex.GetType().Name})."); }
    }

    public override void OnAvailable(Network network) => Note("available", null);

    public override void OnLost(Network network) => Note("lost", null);

    public override void OnCapabilitiesChanged(Network network, NetworkCapabilities caps) => Note("changed", caps);

    private void Note(string what, NetworkCapabilities? caps)
    {
        var line = caps is null ? what : string.Join(", ",
            caps.HasTransport(TransportType.Wifi) ? "Wi-Fi" : caps.HasTransport(TransportType.Cellular) ? "mobile" : caps.HasTransport(TransportType.Ethernet) ? "ethernet" : "other",
            caps.HasCapability(NetCapability.NotMetered) ? "unmetered" : "metered",
            caps.HasCapability(NetCapability.Validated) ? "validated" : "not validated",
            caps.HasTransport(TransportType.Vpn) ? "VPN" : "no VPN");
        if (line == _last) return;
        _last = line;
        Twp.Core.AppLog.Info($"Network: {line}.");
        try { _changed(); } catch (Exception ex) when (ex is not OutOfMemoryException) { Twp.Core.AppLog.Warn($"Network change not handled ({ex.GetType().Name})."); }
    }
}

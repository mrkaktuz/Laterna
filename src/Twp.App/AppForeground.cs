namespace Twp.App;

/// <summary>
/// rc.13 (review): whether the app is on screen. Work done only for the person looking at the player — preparing the
/// next wallpaper, making small copies of the mix — stops when the app goes to the background (Android: onPause) and
/// goes on when it comes back. Desktop: always on.
/// </summary>
public static class AppForeground
{
    private static volatile bool _on = true;

    public static bool IsOn => _on;

    public static event Action<bool>? Changed;

    public static void Set(bool on)
    {
        if (_on == on) return;
        _on = on;
        Changed?.Invoke(on);
    }
}

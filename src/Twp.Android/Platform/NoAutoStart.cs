using Twp.Core.Abstractions;

namespace Twp.Android.Platform;

/// <summary>Android has no "start with the system" for an app (the background work runs without it, I3).</summary>
internal sealed class NoAutoStart : IAutoStart
{
    public bool IsSupported => false;
    public bool IsEnabled => false;
    public void SetEnabled(bool enabled) { }
}

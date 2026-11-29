using Twp.App;
using Twp.Core.Settings;

namespace Twp.App.Tests;

/// <summary>I7: the sync job's network follows the setting (the mapping, checked without Android).</summary>
public class I7NetworkTests
{
    [Fact]
    public void TheSyncJobWaitsForWifiUnlessAnyNetworkIsSet()
    {
        Assert.True(BackgroundWork.SyncNeedsUnmetered(new TwpSettings()));
        Assert.True(BackgroundWork.SyncNeedsUnmetered(new TwpSettings { SyncNetwork = SyncNetwork.WifiOnly }));
        Assert.False(BackgroundWork.SyncNeedsUnmetered(new TwpSettings { SyncNetwork = SyncNetwork.Any }));
        Assert.True(BackgroundWork.SyncNeedsUnmetered(new TwpSettings { SyncNetwork = (SyncNetwork)9 }));
    }
}

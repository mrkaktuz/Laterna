using Twp.Desktop.Platform;

namespace Twp.Desktop.Tests;

/// <summary>0.4.3: an update keeps the window's state — open before, open after; from the tray, in the tray.</summary>
public class W043UpdateWindowTests
{
    [Fact] // the window's state goes old process → finisher → new process
    public void TheWindowsStateIsPassedOn()
    {
        Assert.Equal([ExeSwap.FinishArg, @"C:\L\Laterna.exe", ExeSwap.WindowArg], ExeSwap.FinisherArgs(@"C:\L\Laterna.exe", window: true));
        Assert.Equal([ExeSwap.FinishArg, @"C:\L\Laterna.exe"], ExeSwap.FinisherArgs(@"C:\L\Laterna.exe", window: false));
        Assert.Equal([ExeSwap.AfterUpdateArg, ExeSwap.WindowArg], ExeSwap.AfterUpdateArgs(window: true));
        Assert.Equal([ExeSwap.AfterUpdateArg], ExeSwap.AfterUpdateArgs(window: false)); // as 0.4.2 started it: the tray
    }

    [Fact] // the log says where the update was started from
    public void TheInstallLineSaysWhereFrom()
    {
        Assert.Contains("from the window", Program.InstallLine("0.4.3-dev", windowOpen: true));
        Assert.Contains("from the tray", Program.InstallLine("0.4.3-dev", windowOpen: false));
        Assert.DoesNotContain("from the tray", Program.InstallLine("0.4.3-dev", windowOpen: true));
    }
}

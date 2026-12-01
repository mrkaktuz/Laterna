namespace Twp.Core.Update;

/// <summary>
/// 0.3.0: where a build goes. The channel is the suffix of the version: <c>X.Y.Z</c> — stable (a GitHub release, for
/// the stores), <c>X.Y.Z-beta</c> — testers, <c>X.Y.Z-dev</c> — the developers (both GitHub pre-releases). One version
/// can be built for several channels from one commit.
/// </summary>
public enum ReleaseChannel
{
    Stable,
    Beta,
    Dev,
}

public static class ReleaseChannels
{
    /// <summary>The channel of a version; null for anything else (0.2.0-rc.N of the earlier scheme, test builds).</summary>
    public static ReleaseChannel? Of(SemVer version) => version.Pre switch
    {
        "" => ReleaseChannel.Stable,
        "beta" => ReleaseChannel.Beta,
        "dev" => ReleaseChannel.Dev,
        _ => null,
    };

    /// <summary>
    /// What a build on <paramref name="mine"/> updates to: its own channel and the more stable ones (beta takes a newer
    /// stable too — a fix that went straight to stable reaches the testers; dev takes beta and stable).
    /// </summary>
    public static bool Takes(ReleaseChannel mine, ReleaseChannel release) => release <= mine;

    /// <summary>X.Y.Z only: one version on two channels is the same code.</summary>
    public static SemVer Core(SemVer v) => v with { Pre = "" };

    public static string Suffix(ReleaseChannel c) => c switch
    {
        ReleaseChannel.Beta => "-beta",
        ReleaseChannel.Dev => "-dev",
        _ => "",
    };
}

namespace Twp.Core.Platform;

/// <summary>Why the Windows app started — written in the first line of the log, so a missed autostart can be seen.</summary>
public static class StartReason
{
    public const string Autostart = "autostart", Manual = "manual", UpdateRestart = "update restart", ContextMenu = "context menu";

    /// <summary>
    /// A restart after an update wins (it carries no autostart argument); then Windows at sign-in; then the desktop menu's
    /// item (0.4.1); else by hand.
    /// </summary>
    public static string Of(bool autostartArgument, bool afterUpdate, bool nextArgument = false) =>
        afterUpdate ? UpdateRestart : autostartArgument ? Autostart : nextArgument ? ContextMenu : Manual;
}

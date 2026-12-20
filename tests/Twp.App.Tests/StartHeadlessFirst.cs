[assembly: AssemblyFixture(typeof(Twp.App.Tests.StartHeadlessFirst))]

namespace Twp.App.Tests;

/// <summary>
/// The headless session starts before any test of this assembly (an assembly fixture is made before the first test): an
/// Avalonia object made first on a test's own thread bound the dispatcher there and the session failed to start for the
/// other classes (CI, 19.12.2026). The session's thread takes the dispatcher only at its first dispatch, so one empty
/// dispatch here makes it the UI thread before any test runs (the session alone still lost to a test, CI 19.12 evening).
/// </summary>
public sealed class StartHeadlessFirst
{
    public StartHeadlessFirst() =>
        HeadlessApp.Session.Dispatch(() => { }, CancellationToken.None).GetAwaiter().GetResult();
}

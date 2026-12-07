namespace Twp.Core;

public static class TaskExtensions
{
    /// <summary>
    /// For a task we stopped waiting for (timeout via WaitAsync): observe its later failure so it does not
    /// surface as an "unobserved task exception".
    /// </summary>
    public static void ObserveLater(this Task task) =>
        task.ContinueWith(static t => _ = t.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
}

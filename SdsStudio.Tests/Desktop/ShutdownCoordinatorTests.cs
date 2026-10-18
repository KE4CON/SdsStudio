using System.ComponentModel;

using SdsStudio.Desktop;

namespace SdsStudio.Tests.Desktop;

// Regression: App wired ShutdownRequested to an async lambda that was never awaited, so the app
// could exit before LiveSession/ActivityStore finished disposing.
public class ShutdownCoordinatorTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task First_request_is_cancelled_and_shutdown_waits_for_dispose()
    {
        var disposeGate = new TaskCompletionSource();
        var disposed = false;
        var shutdowns = 0;
        var c = new ShutdownCoordinator(async () => { await disposeGate.Task; disposed = true; },
            () => Interlocked.Increment(ref shutdowns));

        var first = new CancelEventArgs();
        c.OnShutdownRequested(null, first);
        Assert.True(first.Cancel);
        Assert.Equal(0, shutdowns);                 // still disposing

        var impatient = new CancelEventArgs();      // user clicks close again meanwhile
        c.OnShutdownRequested(null, impatient);
        Assert.True(impatient.Cancel);

        disposeGate.SetResult();
        await c.Completion!.WaitAsync(Generous);
        Assert.True(disposed);
        Assert.Equal(1, shutdowns);

        var ours = new CancelEventArgs();           // the real shutdown we triggered: let through, no loop
        c.OnShutdownRequested(null, ours);
        Assert.False(ours.Cancel);
        Assert.Equal(1, shutdowns);
    }

    [Fact]
    public async Task Hung_dispose_is_bounded_by_the_timeout()
    {
        var logs = new List<string>();
        var shutdowns = 0;
        var c = new ShutdownCoordinator(() => new ValueTask(Task.Delay(Timeout.Infinite)),
            () => Interlocked.Increment(ref shutdowns), TimeSpan.FromMilliseconds(100), logs.Add);

        c.OnShutdownRequested(null, new CancelEventArgs());
        await c.Completion!.WaitAsync(Generous);

        Assert.Equal(1, shutdowns);
        Assert.Contains(logs, l => l.Contains("did not finish"));
    }

    [Fact]
    public async Task Failing_dispose_is_logged_and_still_shuts_down()
    {
        var logs = new List<string>();
        var shutdowns = 0;
        var c = new ShutdownCoordinator(() => throw new IOException("disk gone"),
            () => Interlocked.Increment(ref shutdowns), log: logs.Add);

        c.OnShutdownRequested(null, new CancelEventArgs());
        await c.Completion!.WaitAsync(Generous);

        Assert.Equal(1, shutdowns);
        Assert.Contains(logs, l => l.Contains("disk gone"));
    }
}

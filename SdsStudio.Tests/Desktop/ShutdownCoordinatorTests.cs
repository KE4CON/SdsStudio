using System.ComponentModel;

using SdsStudio.Desktop;

namespace SdsStudio.Tests.Desktop;

// Regression: App wired ShutdownRequested to an async lambda that was never awaited, so the app
// could exit before LiveSession/ActivityStore finished disposing.
[Collection(SerialIoCollection.Name)]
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

    // ------------------------------------------------------------------ unsaved-changes confirm step

    [Fact]
    public async Task Confirm_cancelled_keeps_the_app_running_and_the_next_request_asks_again()
    {
        var answers = new Queue<bool>(new[] { false, true });
        var asked = 0;
        var disposed = 0;
        var shutdowns = 0;
        var c = new ShutdownCoordinator(() => { disposed++; return ValueTask.CompletedTask; },
            () => shutdowns++, confirmAsync: () => { asked++; return Task.FromResult(answers.Dequeue()); });

        var first = new CancelEventArgs();
        c.OnShutdownRequested(null, first);
        Assert.True(first.Cancel);
        await c.Completion!.WaitAsync(Generous);
        Assert.Equal((1, 0, 0), (asked, disposed, shutdowns)); // Cancel: nothing disposed, still running

        var second = new CancelEventArgs();
        c.OnShutdownRequested(null, second);
        Assert.True(second.Cancel);
        await c.Completion!.WaitAsync(Generous);
        Assert.Equal((2, 1, 1), (asked, disposed, shutdowns));

        var ours = new CancelEventArgs();
        c.OnShutdownRequested(null, ours);
        Assert.False(ours.Cancel);
    }

    [Fact]
    public async Task Requests_while_the_prompt_is_open_are_held_without_asking_twice()
    {
        var answer = new TaskCompletionSource<bool>();
        var asked = 0;
        var shutdowns = 0;
        var c = new ShutdownCoordinator(() => ValueTask.CompletedTask, () => shutdowns++,
            confirmAsync: () => { asked++; return answer.Task; });

        c.OnShutdownRequested(null, new CancelEventArgs());
        var impatient = new CancelEventArgs();
        c.OnShutdownRequested(null, impatient);
        Assert.True(impatient.Cancel);
        Assert.Equal(1, asked);

        answer.SetResult(true);
        await c.Completion!.WaitAsync(Generous);
        Assert.Equal(1, shutdowns);
    }

    [Fact]
    public async Task A_failing_confirm_step_keeps_the_app_open()
    {
        var logs = new List<string>();
        var shutdowns = 0;
        var c = new ShutdownCoordinator(() => ValueTask.CompletedTask, () => shutdowns++, log: logs.Add,
            confirmAsync: () => throw new InvalidOperationException("no owner window"));

        c.OnShutdownRequested(null, new CancelEventArgs());
        await c.Completion!.WaitAsync(Generous);

        Assert.Equal(0, shutdowns);
        Assert.Contains(logs, l => l.Contains("stays open") && l.Contains("no owner window"));
    }
}

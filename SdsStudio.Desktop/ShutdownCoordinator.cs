using System.ComponentModel;
using System.Diagnostics;

namespace SdsStudio.Desktop;

/// <summary>
/// Makes app shutdown wait for asynchronous cleanup (closing the scanner connection, flushing queued
/// hits to the activity store, stopping audio). Avalonia raises ShutdownRequested synchronously, so an
/// <c>async</c> handler there is never awaited and the process can exit mid-dispose. The standard
/// pattern used here: cancel the FIRST request, dispose (bounded by a timeout), then shut down for
/// real. Every later request is let through, so it cannot loop.
/// </summary>
public sealed class ShutdownCoordinator
{
    /// <summary>How long shutdown waits for cleanup before giving up and exiting anyway.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private enum State { Idle, Disposing, Done }

    private readonly Func<ValueTask> _disposeAsync;
    private readonly Action _shutdown;
    private readonly TimeSpan _timeout;
    private readonly Action<string> _log;
    private State _state;

    /// <param name="disposeAsync">The cleanup to finish before exiting.</param>
    /// <param name="shutdown">Performs the real shutdown (e.g. <c>desktop.Shutdown()</c>); called exactly once.</param>
    /// <param name="timeout">Upper bound on the wait (default <see cref="DefaultTimeout"/>).</param>
    /// <param name="log">Where cleanup failures go (default: Trace).</param>
    public ShutdownCoordinator(Func<ValueTask> disposeAsync, Action shutdown, TimeSpan? timeout = null, Action<string>? log = null)
    {
        _disposeAsync = disposeAsync ?? throw new ArgumentNullException(nameof(disposeAsync));
        _shutdown = shutdown ?? throw new ArgumentNullException(nameof(shutdown));
        _timeout = timeout ?? DefaultTimeout;
        _log = log ?? (m => Trace.WriteLine(m));
    }

    /// <summary>The cleanup-then-shutdown run, once the first request has arrived (for tests).</summary>
    public Task? Completion { get; private set; }

    /// <summary>Subscribe to <c>IClassicDesktopStyleApplicationLifetime.ShutdownRequested</c>. Call on the UI thread.</summary>
    public void OnShutdownRequested(object? sender, CancelEventArgs e)
    {
        switch (_state)
        {
            case State.Done:
                return;                 // cleanup finished: let this (our own) shutdown through
            case State.Disposing:
                e.Cancel = true;        // a second click while cleaning up: keep waiting
                return;
            default:
                e.Cancel = true;
                _state = State.Disposing;
                Completion = RunAsync();
                return;
        }
    }

    private async Task RunAsync()
    {
        try
        {
            // No ConfigureAwait(false): the continuation (and so _shutdown) returns to the UI thread.
            await _disposeAsync().AsTask().WaitAsync(_timeout);
        }
        catch (TimeoutException)
        {
            _log($"Shutdown: cleanup did not finish within {_timeout.TotalSeconds:0} s; exiting anyway.");
        }
        catch (Exception ex)
        {
            _log($"Shutdown: cleanup failed: {ex}");
        }
        finally
        {
            _state = State.Done;
            _shutdown();
        }
    }
}

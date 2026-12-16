/**
* TestEditorLoop.cs
* Author: Eric Hooks, 2026
* Purpose: A test's stand-in for the editor's loop, as the core's tests have it: both the
* loop features post work to and the synchronization context awaits come back to, so a
* command that awaits a dialog and the work it posts run on the test's thread, when the test
* runs them.
*/

using Termde.Sdk.Threading;

namespace Termde.Extensions.FileFinder.Tests;

/**
* <summary>
* The editor's loop and the synchronization context of the test's thread: work posted to
* either waits until the test runs it, so a command's awaits come back to the test's
* thread, as they come back to the loop's.
* </summary>
*/
internal sealed class TestEditorLoop : SynchronizationContext, IEditorLoop
{
    /** <summary>The work posted and not yet run.</summary> */
    private readonly Queue<Action> _posted = [];

    /** <inheritdoc/> */
    public void Post(Action work)
    {
        lock (_posted)
        {
            _posted.Enqueue(work);
            Monitor.Pulse(_posted);
        }
    }

    /** <inheritdoc/> */
    public override void Post(SendOrPostCallback d, object? state)
    {
        Post(() => d(state));
    }

    /**
    * <summary>
    * Runs work on this context, then everything posted until nothing is left.
    * </summary>
    * <param name="work">The work.</param>
    */
    public void Run(Action work)
    {
        SynchronizationContext? previous = Current;
        SetSynchronizationContext(this);
        try
        {
            work();
            while (TryTake(TimeSpan.Zero) is { } posted)
            {
                posted();
            }
        }
        finally
        {
            SetSynchronizationContext(previous);
        }
    }

    /**
    * <summary>
    * Runs what is posted until a condition holds, as when a save finishes on another
    * thread; fails after five seconds.
    * </summary>
    * <param name="condition">The condition.</param>
    */
    public void Until(Func<bool> condition)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(5);
        Run(() => { });
        while (!condition())
        {
            TimeSpan left = end - DateTime.UtcNow;
            Assert.True(left > TimeSpan.Zero, "The condition did not come true in five seconds.");
            if (TryTake(left) is { } posted)
            {
                Run(posted);
            }
        }
    }

    /**
    * <summary>
    * Takes the next work posted, waiting for it up to a time.
    * </summary>
    * <param name="wait">How long to wait.</param>
    * <returns>The work; null when none came.</returns>
    */
    private Action? TryTake(TimeSpan wait)
    {
        lock (_posted)
        {
            if (_posted.Count == 0 && wait > TimeSpan.Zero)
            {
                Monitor.Wait(_posted, wait);
            }

            return _posted.Count > 0 ? _posted.Dequeue() : null;
        }
    }
}

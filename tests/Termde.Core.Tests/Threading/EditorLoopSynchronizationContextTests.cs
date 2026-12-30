/**
* EditorLoopSynchronizationContextTests.cs
* Author: Eric Hooks, 2026
* Purpose: Tests of the context termde's startup runs under: what resumes after an await waits
* for the editor's loop, behind the work posted before it, instead of running at once on the
* thread that finished what was awaited (findings/0045).
*/

using Termde.Core.Threading;

namespace Termde.Core.Tests.Threading;

/**
* <summary>
* Tests of <see cref="EditorLoopSynchronizationContext"/> with a real <see cref="EditorLoop"/>.
* </summary>
*/
public sealed class EditorLoopSynchronizationContextTests
{
    /**
    * <summary>
    * An await begun under the context resumes on the loop once it runs, after the work
    * posted to the loop before it, and not before, even when what it awaited finished.
    * </summary>
    * <returns>A task that completes when the test is done.</returns>
    */
    [Fact]
    public async Task WhatResumesWaitsForTheLoop()
    {
        EditorLoop loop = new();
        List<string> ran = [];
        TaskCompletionSource awaited = new();
        Task resumed;
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new EditorLoopSynchronizationContext(loop));
        try
        {
            loop.Post(() => ran.Add("posted"));
            resumed = ResumeAsync(awaited.Task, ran);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        awaited.SetResult();
        Assert.Empty(ran);
        Assert.False(resumed.IsCompleted);

        QueueContext frontend = new();
        loop.Attach(frontend);
        frontend.RunAll();
        Assert.Equal(["posted", "resumed"], ran);
        await resumed;
    }

    /**
    * <summary>
    * Awaits a task, then records that it resumed.
    * </summary>
    * <param name="task">The task.</param>
    * <param name="ran">Where "resumed" goes.</param>
    * <returns>A task that completes once it resumed.</returns>
    */
    private static async Task ResumeAsync(Task task, List<string> ran)
    {
        await task;
        ran.Add("resumed");
    }

    /**
    * <summary>
    * A frontend's context that keeps the work posted to it until the test runs it.
    * </summary>
    */
    private sealed class QueueContext : SynchronizationContext
    {
        /** <summary>The work posted, in order.</summary> */
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _posted = new();

        /** <inheritdoc/> */
        public override void Post(SendOrPostCallback d, object? state)
        {
            _posted.Enqueue((d, state));
        }

        /** <summary>Runs the work posted, and what that posts, in order.</summary> */
        public void RunAll()
        {
            while (_posted.TryDequeue(out (SendOrPostCallback Callback, object? State) work))
            {
                work.Callback(work.State);
            }
        }
    }
}

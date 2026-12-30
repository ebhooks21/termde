/**
* EditorLoopSynchronizationContext.cs
* Author: Eric Hooks, 2026
* Purpose: A synchronization context that hands work to the editor's loop, for the main thread
* while the host starts: what resumes after an await then waits for the loop, as work posted
* does, instead of running on the thread pool beside the startup (findings/0045).
*/

using Termde.Sdk.Threading;

namespace Termde.Core.Threading;

/**
* <summary>
* Posts work to the editor's loop. The hosted services start on the main thread, the loop's
* thread, before the frontend's loop runs and puts its own context in place; an await begun
* then, such as the Explorer's first listing, would otherwise resume on the thread pool and
* change the workbench while the startup does.
* </summary>
*/
public sealed class EditorLoopSynchronizationContext : SynchronizationContext
{
    /** <summary>The loop the work goes to.</summary> */
    private readonly IEditorLoop _loop;

    /**
    * <summary>
    * Creates the context.
    * </summary>
    * <param name="loop">The loop the work goes to: held until it starts, dropped after it ends.</param>
    */
    public EditorLoopSynchronizationContext(IEditorLoop loop)
    {
        ArgumentNullException.ThrowIfNull(loop);
        _loop = loop;
    }

    /** <inheritdoc/> */
    public override void Post(SendOrPostCallback d, object? state)
    {
        ArgumentNullException.ThrowIfNull(d);
        _loop.Post(() => d(state));
    }

    /** <inheritdoc/> */
    public override SynchronizationContext CreateCopy()
    {
        return new EditorLoopSynchronizationContext(_loop);
    }
}

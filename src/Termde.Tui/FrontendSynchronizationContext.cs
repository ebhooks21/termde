/**
* FrontendSynchronizationContext.cs
* Author: Eric Hooks, 2026
* Purpose: Makes code that awaits on the frontend's loop thread continue on that thread,
* by queuing continuations as events for the loop, so the editor's state is only ever
* touched from one thread.
*/

namespace Termde.Tui;

/**
* <summary>
* The synchronization context of the frontend's loop thread. An asynchronous command that
* starts on the loop (from a key press) and awaits file or process work continues on the
* loop thread, queued behind the input that arrived meanwhile.
* </summary>
* <param name="post">Queues an event for the loop.</param>
*/
internal sealed class FrontendSynchronizationContext(Action<FrontendEvent> post) : SynchronizationContext
{
    /** <inheritdoc/> */
    public override void Post(SendOrPostCallback d, object? state)
    {
        ArgumentNullException.ThrowIfNull(d);
        post(new FrontendEvent.Callback(d, state));
    }

    /**
    * <summary>
    * Not supported: waiting for the loop from another thread could wait forever once the
    * loop has ended. Use <see cref="Post"/>.
    * </summary>
    * <param name="d">The callback.</param>
    * <param name="state">Its argument.</param>
    * <exception cref="NotSupportedException">Always.</exception>
    */
    public override void Send(SendOrPostCallback d, object? state)
    {
        throw new NotSupportedException("The frontend's loop does not run callbacks synchronously for other threads; post them instead.");
    }

    /** <inheritdoc/> */
    public override SynchronizationContext CreateCopy()
    {
        return this;
    }
}

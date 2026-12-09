/**
* EditorLoop.cs
* Author: Eric Hooks, 2026
* Purpose: Hands work from other threads to the editor's loop thread through the
* synchronization context of the frontend's loop, holding it until the loop starts.
*/

using Termde.Sdk.Threading;

namespace Termde.Core.Threading;

/**
* <summary>
* The editor's loop as the core sees it. The frontend attaches its loop's synchronization
* context when the loop starts and detaches it when the loop ends; work posted before that
* waits, and work posted after it is dropped. Thread-safe.
* </summary>
*/
public sealed class EditorLoop : IEditorLoop
{
    /** <summary>Guards the context and the waiting work.</summary> */
    private readonly Lock _gate = new();

    /** <summary>The loop's context while the loop runs.</summary> */
    private SynchronizationContext? _context;

    /** <summary>Work posted before the loop started; null once it has started.</summary> */
    private List<Action>? _waiting = [];

    /** <inheritdoc/> */
    public void Post(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        lock (_gate)
        {
            if (_context is { } context)
            {
                context.Post(Run, work);
            }
            else
            {
                _waiting?.Add(work);
            }
        }
    }

    /**
    * <summary>
    * Starts sending work to the loop, beginning with the work that waited for it. Called on
    * the loop thread as the loop starts.
    * </summary>
    * <param name="context">The loop's synchronization context, which runs posted work on the loop and logs its exceptions.</param>
    */
    public void Attach(SynchronizationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        lock (_gate)
        {
            _context = context;
            foreach (Action work in _waiting ?? [])
            {
                context.Post(Run, work);
            }

            _waiting = null;
        }
    }

    /**
    * <summary>
    * Stops sending work to the loop, as it ends; work posted from now on is dropped.
    * </summary>
    */
    public void Detach()
    {
        lock (_gate)
        {
            _context = null;
            _waiting = null;
        }
    }

    /**
    * <summary>
    * Runs posted work.
    * </summary>
    * <param name="state">The work, an <see cref="Action"/>.</param>
    */
    private static void Run(object? state)
    {
        ((Action)state!)();
    }
}

/**
* IEditorLoop.cs
* Author: Eric Hooks, 2026
* Purpose: Declares how work from other threads (file watchers, timers, external programs)
* reaches the editor's loop thread, where the editor's state lives.
*/

namespace Termde.Sdk.Threading;

/**
* <summary>
* The editor's loop: the one thread that owns the editor's state. Code running on another
* thread posts the work that touches that state here.
* </summary>
*/
public interface IEditorLoop
{
    /**
    * <summary>
    * Runs work on the loop thread, after the work already queued. Safe to call from any
    * thread. Work posted before the loop starts runs when it starts; work posted after it
    * ended is dropped. An exception thrown by the work is logged and does not stop the loop.
    * </summary>
    * <param name="work">The work.</param>
    */
    void Post(Action work);
}

/**
* WorkspaceSwitch.cs
* Author: Eric Hooks, 2026
* Purpose: Carries the request to open another folder from the commands to the program: the
* folder is kept, and termde is asked to quit, after which the program starts termde again
* in that folder, in the same process and terminal.
*/

using Termde.Sdk.Events;

namespace Termde.Core.Workspaces;

/**
* <summary>
* The folder termde opens next. Everything termde holds (buffers, settings, the Explorer,
* the workspace) belongs to the folder it opened, so another folder opens as termde started
* anew in it, as VS Code opens a folder in a new window: the program ends this run and starts
* the next with the folder as its path.
* </summary>
* <param name="events">Announces the quit that ends this run.</param>
*/
public sealed class WorkspaceSwitch(IEventBus events)
{
    /** <summary>The folder to open when this run ends; null to end termde.</summary> */
    public string? NextFolder { get; private set; }

    /**
    * <summary>
    * Ends this run so that the next one opens a folder. The caller has already asked about
    * unsaved changes.
    * </summary>
    * <param name="folder">The folder, as a full path.</param>
    */
    public void Open(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        NextFolder = folder;
        events.Publish(new QuitRequested());
    }
}

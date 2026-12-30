/**
* SessionRestoring.cs
* Author: Eric Hooks, 2026
* Purpose: Restores the workspace's session when the host starts: after the configuration is
* loaded, the icon bar's first view is shown, and the buffers are watched, and before the
* files named on the command line open, so the last of those is the one on top. The workbench
* is given the window's size first, so the session is laid out as the first frame shows it.
* Program saves the session once the frontend stops.
*/

using Microsoft.Extensions.Hosting;
using Termde.Core.Editors;
using Termde.Core.Sessions;
using Termde.Core.Views;
using Termde.Tui.Terminal;

namespace Termde.App.Hosting;

/**
* <summary>
* Restores the session through <see cref="SessionService"/>, which does nothing in a plain
* folder. It runs on the main thread before the frontend starts, as the editor's loop work
* does, so the first frame shows the session restored.
* </summary>
*/
internal sealed class SessionRestoring : IHostedService
{
    /** <summary>Restores the session.</summary> */
    private readonly SessionService _sessions;

    /** <summary>Keeps the buffers and the editors in step; asked for so it exists before the first editor is restored.</summary> */
    private readonly EditorService _editors;

    /** <summary>The workbench the session is restored in.</summary> */
    private readonly Workbench _workbench;

    /** <summary>The terminal, whose window's size the workbench is given.</summary> */
    private readonly ITerminalDevice _device;

    /**
    * <summary>
    * Creates the service.
    * </summary>
    * <param name="sessions">Restores the session.</param>
    * <param name="editors">Keeps the buffers and the editors in step.</param>
    * <param name="workbench">The workbench the session is restored in.</param>
    * <param name="device">The terminal, whose window's size the workbench is given.</param>
    */
    public SessionRestoring(SessionService sessions, EditorService editors, Workbench workbench, ITerminalDevice device)
    {
        _sessions = sessions;
        _editors = editors;
        _workbench = workbench;
        _device = device;
    }

    /**
    * <summary>
    * Gives the workbench the window's size, which the frontend gives it again with each
    * frame, then restores the session, if the workspace has one. Without a size nothing is
    * laid out: a panel could not take the focus back, and an editor would not know its rows.
    * </summary>
    * <param name="cancellationToken">Not used: restoring is immediate.</param>
    * <returns>A completed task.</returns>
    */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        TerminalSize size = _device.Size;
        _workbench.SetWindowSize(size.Width, size.Height);
        _sessions.Restore();
        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Does nothing: Program saves the session once the frontend stops, while the editors are
    * still open, before the host stops.
    * </summary>
    * <param name="cancellationToken">Not used.</param>
    * <returns>A completed task.</returns>
    */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

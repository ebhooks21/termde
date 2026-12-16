/**
* WorkspaceOpening.cs
* Author: Eric Hooks, 2026
* Purpose: Opens the workspace when the host starts, before the configuration is loaded, so
* the workspace's settings file is read only when the folder opened is a workspace the user
* trusts. Once termde runs, it remembers the workspace among the recent ones, watches its
* file, and asks about trust the first time.
*/

using Microsoft.Extensions.Hosting;
using Termde.App.CommandLine;
using Termde.Core.Workspaces;

namespace Termde.App.Hosting;

/**
* <summary>
* Opens the workspace. Registered before <see cref="ConfigurationLoading"/>.
* When termde only prints something and exits (--list-keys, --check-config), nothing is
* remembered, watched, or asked.
* </summary>
*/
internal sealed class WorkspaceOpening : IHostedService
{
    /** <summary>The workspace.</summary> */
    private readonly WorkspaceService _workspace;

    /** <summary>Asks about trust and shows Restricted.</summary> */
    private readonly WorkspaceCommands _commands;

    /** <summary>Tells whether termde only prints something and exits.</summary> */
    private readonly CommandLineOptions _options;

    /**
    * <summary>
    * Creates the service.
    * </summary>
    * <param name="workspace">The workspace.</param>
    * <param name="commands">Asks about trust and shows Restricted.</param>
    * <param name="options">The command line.</param>
    */
    public WorkspaceOpening(WorkspaceService workspace, WorkspaceCommands commands, CommandLineOptions options)
    {
        _workspace = workspace;
        _commands = commands;
        _options = options;
    }

    /**
    * <summary>
    * Opens the workspace and, unless termde only prints, remembers it, watches its file, and
    * queues the question about trust for when the frontend runs.
    * </summary>
    * <param name="cancellationToken">Not used: reading one small file is quick.</param>
    * <returns>A completed task.</returns>
    */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _workspace.Open();
        if (!_options.ListKeys && !_options.CheckConfig)
        {
            _workspace.Remember();
            _workspace.StartWatching();
            _commands.Start();
        }

        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Stops watching the workspace file.
    * </summary>
    * <param name="cancellationToken">Not used.</param>
    * <returns>A completed task.</returns>
    */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _workspace.Dispose();
        return Task.CompletedTask;
    }
}

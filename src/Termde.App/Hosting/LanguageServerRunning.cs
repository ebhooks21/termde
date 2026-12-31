/**
* LanguageServerRunning.cs
* Author: Eric Hooks, 2026
* Purpose: Starts the language servers' service with the host, and shuts the servers down when
* termde exits.
*/

using Microsoft.Extensions.Hosting;
using Termde.Lsp;

namespace Termde.App.Hosting;

/**
* <summary>
* Runs the language servers while the host runs.
* </summary>
* <param name="servers">The service.</param>
*/
internal sealed class LanguageServerRunning(LanguageServerService servers) : IHostedService
{
    /**
    * <summary>
    * Has the servers of the open files started, from now on.
    * </summary>
    * <param name="cancellationToken">Not used: the servers start in the background.</param>
    * <returns>A completed task.</returns>
    */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        servers.Start();
        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Shuts the servers down.
    * </summary>
    * <param name="cancellationToken">Not used: one that does not answer is stopped after two seconds.</param>
    * <returns>A task that completes when they are gone.</returns>
    */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return servers.DisposeAsync().AsTask();
    }
}

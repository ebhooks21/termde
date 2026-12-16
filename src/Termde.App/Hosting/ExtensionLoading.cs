/**
* ExtensionLoading.cs
* Author: Eric Hooks, 2026
* Purpose: Turns on termde's extensions when the host starts, after the built-in commands are
* registered and before the key bindings are put in the keymap.
*/

using Microsoft.Extensions.Hosting;
using Termde.Core.Extensions;

namespace Termde.App.Hosting;

/**
* <summary>
* Starts the <see cref="ExtensionHost"/> when the host starts. Registered after
* <see cref="CommandRegistration"/>, so an extension's command with a built-in one's id is
* the one refused, and before <see cref="KeyBindingRegistration"/>, so the bindings of the
* extensions on go in the keymap's layers with the others. The configuration loads after it:
* an extension the user turned off is turned off then, taking its commands and bindings away.
* </summary>
*/
internal sealed class ExtensionLoading : IHostedService
{
    /** <summary>The extension host.</summary> */
    private readonly ExtensionHost _host;

    /**
    * <summary>
    * Creates the service.
    * </summary>
    * <param name="host">The extension host.</param>
    */
    public ExtensionLoading(ExtensionHost host)
    {
        _host = host;
    }

    /**
    * <summary>
    * Turns on the extensions whose settings say so.
    * </summary>
    * <param name="cancellationToken">Not used: turning them on is immediate.</param>
    * <returns>A completed task.</returns>
    */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _host.Start();
        return Task.CompletedTask;
    }

    /**
    * <summary>
    * Does nothing: the extensions stay on until termde exits.
    * </summary>
    * <param name="cancellationToken">Not used.</param>
    * <returns>A completed task.</returns>
    */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

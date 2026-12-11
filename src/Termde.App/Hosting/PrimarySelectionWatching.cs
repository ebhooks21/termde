/**
* PrimarySelectionWatching.cs
* Author: Eric Hooks, 2026
* Purpose: Makes the primary selection's follower when the host starts, so the mouse
* selections and middle clicks in editors use the primary selection from the first.
*/

using Microsoft.Extensions.Hosting;
using Termde.Core.Editors;

namespace Termde.App.Hosting;

/**
* <summary>
* Makes the <see cref="PrimarySelection"/> when the host starts; the container disposes it
* when the host stops.
* </summary>
* <param name="primarySelection">The primary selection's follower, made with this service.</param>
*/
internal sealed class PrimarySelectionWatching(PrimarySelection primarySelection) : IHostedService
{
    /** <summary>The follower, kept so the container makes it with this service.</summary> */
    private readonly PrimarySelection _primarySelection = primarySelection;

    /** <inheritdoc/> */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        GC.KeepAlive(_primarySelection);
        return Task.CompletedTask;
    }

    /** <inheritdoc/> */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

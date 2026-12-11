/**
* DiskChangeWatching.cs
* Author: Eric Hooks, 2026
* Purpose: Starts asking about buffers whose files change on disk while they have unsaved
* changes when the host starts, before any file opens.
*/

using Microsoft.Extensions.Hosting;
using Termde.Core.Editors;

namespace Termde.App.Hosting;

/**
* <summary>
* Makes the <see cref="DiskChangeConfirmation"/> when the host starts, so it watches the
* buffers from the first; the container disposes it when the host stops.
* </summary>
* <param name="confirmation">The confirmation, made with this service.</param>
*/
internal sealed class DiskChangeWatching(DiskChangeConfirmation confirmation) : IHostedService
{
    /** <summary>The confirmation, kept so the container makes it with this service.</summary> */
    private readonly DiskChangeConfirmation _confirmation = confirmation;

    /** <inheritdoc/> */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        GC.KeepAlive(_confirmation);
        return Task.CompletedTask;
    }

    /** <inheritdoc/> */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

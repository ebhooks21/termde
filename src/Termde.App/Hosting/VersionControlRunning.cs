/**
* VersionControlRunning.cs
* Author: Eric Hooks, 2026
* Purpose: Starts following the repositories when the host starts.
*/

using Microsoft.Extensions.Hosting;
using Termde.Core.VersionControl;

namespace Termde.App.Hosting;

/**
* <summary>
* Starts the <see cref="VersionControlService"/>, and has the <see cref="LineChangeService"/> made
* before any editor follows a buffer, and the <see cref="VersionControlView"/> too.
* </summary>
* <param name="repositories">The repositories.</param>
* <param name="lines">Marks the changed lines.</param>
* <param name="view">Shows the branch.</param>
*/
internal sealed class VersionControlRunning(VersionControlService repositories, LineChangeService lines, VersionControlView view) : IHostedService
{
    /** <summary>What the container makes with this one.</summary> */
    private readonly object[] _services = [lines, view];

    /** <inheritdoc/> */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        GC.KeepAlive(_services);
        repositories.Start();
        return Task.CompletedTask;
    }

    /** <inheritdoc/> */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

/**
* SyntaxHighlighting.cs
* Author: Eric Hooks, 2026
* Purpose: Starts highlighting buffers when the host starts, before any file opens.
*/

using Microsoft.Extensions.Hosting;
using Termde.Core.Syntax;

namespace Termde.App.Hosting;

/**
* <summary>
* Makes the <see cref="SyntaxService"/> when the host starts, so it follows the buffers from
* the first, before their editors do; the container disposes it when the host stops.
* </summary>
* <param name="syntax">The service, made with this one.</param>
*/
internal sealed class SyntaxHighlighting(SyntaxService syntax) : IHostedService
{
    /** <summary>The service, kept so the container makes it with this one.</summary> */
    private readonly SyntaxService _syntax = syntax;

    /** <inheritdoc/> */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        GC.KeepAlive(_syntax);
        return Task.CompletedTask;
    }

    /** <inheritdoc/> */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

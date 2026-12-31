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
* Makes the <see cref="SyntaxService"/> and the <see cref="SemanticTokensService"/> when the host starts, so they follow the buffers from
* the first, before their editors do; the container disposes them when the host stops.
* </summary>
* <param name="syntax">Colors code as its grammar says, made with this one.</param>
* <param name="semantics">Colors names as language servers say, made with this one.</param>
*/
internal sealed class SyntaxHighlighting(SyntaxService syntax, SemanticTokensService semantics) : IHostedService
{
    /** <summary>The services, kept so the container makes them with this one.</summary> */
    private readonly object[] _services = [syntax, semantics];

    /** <inheritdoc/> */
    public Task StartAsync(CancellationToken cancellationToken)
    {
        GC.KeepAlive(_services);
        return Task.CompletedTask;
    }

    /** <inheritdoc/> */
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

/**
* InMemoryClipboard.cs
* Author: Eric Hooks, 2026
* Purpose: A clipboard inside termde, used when no system clipboard can be reached (no
* desktop session, or no clipboard tool installed). Copy and paste still work within termde.
*/

namespace Termde.Core.Platform.Clipboard;

/**
* <summary>
* <see cref="IClipboard"/> that keeps the text in memory for the length of the session.
* </summary>
*/
public sealed class InMemoryClipboard : IClipboard
{
    /** <summary>The clipboard's text.</summary> */
    private volatile string _text = string.Empty;

    /** <inheritdoc/> */
    public string Name => "internal";

    /** <inheritdoc/> */
    public Task<string> GetTextAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(_text);
    }

    /** <inheritdoc/> */
    public Task SetTextAsync(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text = text;
        return Task.CompletedTask;
    }
}

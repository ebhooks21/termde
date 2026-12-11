/**
* InMemoryClipboard.cs
* Author: Eric Hooks, 2026
* Purpose: A clipboard inside termde: the primary selection when no clipboard tool can reach
* the desktop's (no desktop session, or no tool installed), so selecting with the mouse and
* pasting with a middle click still work within termde.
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

/**
* Osc52Clipboard.cs
* Author: Eric Hooks, 2026
* Purpose: The clipboard of a session without a clipboard tool, such as over SSH: copied text
* goes to the terminal's clipboard through the frontend (OSC 52), and is kept so pasting
* within termde works. Terminals seldom let a program read their clipboard, so pasting
* other programs' text is the terminal's own paste, which arrives as a bracketed paste.
*/

using Termde.Sdk.Events;

namespace Termde.Core.Platform.Clipboard;

/**
* <summary>
* <see cref="IClipboard"/> that publishes each copy as <see cref="TerminalCopyRequested"/>
* and pastes the text last copied.
* </summary>
* <param name="events">Where the copies are published, for the frontend.</param>
*/
public sealed class Osc52Clipboard(IEventBus events) : IClipboard
{
    /** <summary>The text last copied.</summary> */
    private volatile string _text = string.Empty;

    /** <inheritdoc/> */
    public string Name => "osc52";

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
        events.Publish(new TerminalCopyRequested(text));
        return Task.CompletedTask;
    }
}

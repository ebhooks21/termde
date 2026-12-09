/**
* IClipboard.cs
* Author: Eric Hooks, 2026
* Purpose: Declares access to the system clipboard, used by copy and paste in both the
* standard and the Vim keymaps.
*/

namespace Termde.Core.Platform.Clipboard;

/**
* <summary>
* The clipboard termde copies to and pastes from. On Linux it is the desktop's clipboard,
* reached through a clipboard tool; without one, a clipboard inside termde.
* </summary>
*/
public interface IClipboard
{
    /**
    * <summary>
    * A short name for the clipboard in use, such as "xclip" or "internal", for the log and
    * for diagnostics shown to the user.
    * </summary>
    */
    string Name { get; }

    /**
    * <summary>
    * Reads the clipboard's text.
    * </summary>
    * <param name="cancellationToken">Stops waiting for the clipboard.</param>
    * <returns>The text, exactly as copied; empty when the clipboard is empty or holds no text.</returns>
    */
    Task<string> GetTextAsync(CancellationToken cancellationToken);

    /**
    * <summary>
    * Replaces the clipboard's content with text.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="cancellationToken">Stops waiting for the clipboard.</param>
    * <returns>A task that completes when the text is on the clipboard.</returns>
    * <exception cref="IOException">The clipboard could not be written.</exception>
    */
    Task SetTextAsync(string text, CancellationToken cancellationToken);
}

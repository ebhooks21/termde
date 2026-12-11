/**
* Clipboards.cs
* Author: Eric Hooks, 2026
* Purpose: The two clipboards of an X11 or Wayland desktop that termde uses: the clipboard,
* for Copy, Cut, and Paste, and the primary selection, which holds the text last selected
* with the mouse and which a middle click pastes.
*/

namespace Termde.Core.Platform.Clipboard;

/**
* <summary>
* The clipboard and the primary selection, as <see cref="CommandClipboard.Detect"/> chose
* them for the session.
* </summary>
* <param name="Clipboard">The clipboard: Copy, Cut, and Paste.</param>
* <param name="PrimarySelection">The primary selection: text selected with the mouse, pasted by a middle click.</param>
*/
public sealed record Clipboards(IClipboard Clipboard, IClipboard PrimarySelection);

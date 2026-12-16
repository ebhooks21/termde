/**
* IFileOpener.cs
* Author: Eric Hooks, 2026
* Purpose: The contract that opens files in editors, for features that find files, such as a
* file finder: in a tab of their own, or in the tab on top in place of the file it shows.
*/

namespace Termde.Sdk.Views;

/**
* <summary>
* Where a file opened goes when it has no editor yet. A file open already always comes to
* the top in the tab it has.
* </summary>
*/
public enum EditorPlacement
{
    /** <summary>A new tab after the others.</summary> */
    OwnTab,

    /**
    * <summary>
    * The tab on top, in place of the file it shows, whose buffer stays open without a tab
    * (unsaved changes too, which quitting asks about), as Vim's <c>:e</c> keeps it; opening
    * that file again shows it. A new tab when the tab on top shows no file, or none is open.
    * </summary>
    */
    ActiveTab,
}

/**
* <summary>
* Opens files in editors, as Open File does: a file that looks binary is asked about first,
* and one that cannot be opened is reported as a notification. Call it on the editor's loop
* thread.
* </summary>
*/
public interface IFileOpener
{
    /**
    * <summary>
    * Opens a file in an editor on top, with the keyboard in it.
    * </summary>
    * <param name="path">The file's full path.</param>
    * <param name="placement">Where its editor goes when it has none yet.</param>
    * <returns>True when it opened now; false when it is asked about first (a binary file) or cannot be opened (reported).</returns>
    */
    bool OpenFile(string path, EditorPlacement placement = EditorPlacement.OwnTab);
}

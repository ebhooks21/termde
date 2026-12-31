/**
* PlaceHistory.cs
* Author: Eric Hooks, 2026
* Purpose: Goes to places in files, and remembers where the cursor was before, to go back.
*/

using Termde.Core.Editors;
using Termde.Core.Files;
using Termde.Core.Views;
using Termde.Sdk.Text;

namespace Termde.Core.Navigation;

/**
* <summary>
* The places left for others, such as a definition or a problem. Vim mode has its own list of
* jumps besides, which Ctrl-O goes through.
* </summary>
* <param name="files">Opens files.</param>
* <param name="workbench">Shows them.</param>
*/
public sealed class PlaceHistory(FileActions files, Workbench workbench)
{
    /** <summary>The most places remembered.</summary> */
    private const int MostPlaces = 100;

    /** <summary>The places, the oldest first.</summary> */
    private readonly List<(string Path, TextPosition Position)> _places = [];

    /** <summary>Which of them is shown, after going back; their count when none is.</summary> */
    private int _index;

    /**
    * <summary>
    * Opens a file with the cursor at a place, and remembers the place left.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="position">The place.</param>
    * <returns>False when the file cannot be opened, which the user is told.</returns>
    */
    public bool GoTo(string path, TextPosition position)
    {
        (string Path, TextPosition Position)? left = Here();
        if (!Show(path, position))
        {
            return false;
        }

        if (left is { } place && place != Here())
        {
            _places.RemoveRange(_index, _places.Count - _index);
            _places.Add(place);
            _places.RemoveRange(0, Math.Max(0, _places.Count - MostPlaces));
            _index = _places.Count;
        }

        return true;
    }

    /**
    * <summary>
    * Goes back to the last place left, or forward again.
    * </summary>
    * <param name="back">True for back.</param>
    * <returns>False when there is none.</returns>
    */
    public bool Step(bool back)
    {
        int target = _index + (back ? -1 : 1);
        if (target < 0 || target >= _places.Count)
        {
            return false;
        }

        // The way there leads back here
        if (Here() is { } here)
        {
            if (_index == _places.Count)
            {
                _places.Add(here);
            }
            else
            {
                _places[_index] = here;
            }
        }

        _index = target;
        (string path, TextPosition position) = _places[target];
        Show(path, position);
        return true;
    }

    /**
    * <summary>
    * Tells where the cursor is.
    * </summary>
    * <returns>The place; null when no file is shown.</returns>
    */
    private (string Path, TextPosition Position)? Here()
    {
        return workbench.ActiveEditor is { Buffer.Path: { } path } editor ? (path, editor.Text.GetPosition(editor.Selections.Primary.Active)) : null;
    }

    /**
    * <summary>
    * Shows a place.
    * </summary>
    * <param name="path">The file.</param>
    * <param name="position">The place.</param>
    * <returns>False when the file cannot be opened.</returns>
    */
    private bool Show(string path, TextPosition position)
    {
        bool isShown = workbench.ActiveEditor?.Buffer.Path is { } shown && FilePaths.Comparer.Equals(shown, path);
        if (files.Open(path) is not { } editor)
        {
            return false;
        }

        editor.GoTo(position, isJump: isShown);
        return true;
    }
}

/**
* InputHistory.cs
* Author: Eric Hooks, 2026
* Purpose: What was typed in a line before, such as Vim's searches, to go back through.
*/
namespace Termde.Core.Views;

/**
* <summary>
* The texts entered in a line, oldest first. Going back shows those that start as the text
* typed does, as in Vim, and past the newest one the typed text comes back.
* </summary>
*/
public sealed class InputHistory
{
    /** <summary>The most texts kept.</summary> */
    public const int Limit = 200;

    /** <summary>The texts, oldest first, each once.</summary> */
    private readonly List<string> _entries = [];

    /** <summary>The one shown; the count of them for the text typed.</summary> */
    private int _shown;

    /** <summary>What was typed before going back.</summary> */
    private string _typed = string.Empty;

    /** <summary>The texts, oldest first.</summary> */
    public IReadOnlyList<string> Entries => _entries;

    /**
    * <summary>
    * Adds a text as the newest, and starts from it the next time.
    * </summary>
    * <param name="text">The text; an empty one is left out.</param>
    */
    public void Add(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 0)
        {
            _entries.Remove(text);
            _entries.Add(text);
            if (_entries.Count > Limit)
            {
                _entries.RemoveAt(0);
            }
        }

        Reset();
    }

    /**
    * <summary>
    * Goes on from the newest text again, as when a line is opened or its text edited.
    * </summary>
    */
    public void Reset()
    {
        _shown = _entries.Count;
    }

    /**
    * <summary>
    * Goes to an older or a newer text that starts as the typed one does.
    * </summary>
    * <param name="older">True for an older one.</param>
    * <param name="current">The text in the line, which is the one typed unless an entry is shown.</param>
    * <returns>The text to show; null when there is none that way.</returns>
    */
    public string? Step(bool older, string current)
    {
        if (_shown == _entries.Count)
        {
            _typed = current;
        }

        for (int index = _shown + (older ? -1 : 1); index >= 0 && index <= _entries.Count; index += older ? -1 : 1)
        {
            string text = index == _entries.Count ? _typed : _entries[index];
            if (index == _entries.Count || text.StartsWith(_typed, StringComparison.Ordinal))
            {
                _shown = index;
                return text;
            }
        }

        return null;
    }
}

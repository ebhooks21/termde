/**
* VimChange.cs
* Author: Eric Hooks, 2026
* Purpose: A change made in Vim mode, kept so . can make it again: how it starts, the mode it
* types in, and what was typed; and one stay in Insert or Replace mode while it lasts.
*/

using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* A change that can be made again.
* </summary>
* <param name="Start">Makes the change, or its part before typing, at the cursor, with a count; false when it does not apply there, and nothing changed.</param>
*/
internal sealed record VimChange(Func<Editor, int?, bool> Start)
{
    /** <summary>The mode it types in; null for a change that types nothing.</summary> */
    public VimMode? Types { get; init; }

    /** <summary>Whether its count is how often the text is typed, as for i; otherwise it is <see cref="Start"/>'s, as for c.</summary> */
    public bool CountsText { get; init; }

    /** <summary>What comes before each repetition of the text, as a new line does for o.</summary> */
    public Action<Editor>? Between { get; init; }

    /** <summary>Whether undo returns to where the cursor was before it started, rather than to where it typed.</summary> */
    public bool ReturnsToCursor { get; init; }

    /** <summary>Whether it starts by indenting its line, so the indentation goes when nothing is typed after it.</summary> */
    public bool Indents { get; init; }

    /** <summary>Whether the cursor ends where the block selected starts, as after I and A, rather than on the last character typed.</summary> */
    public bool EndsAtBlock { get; init; }

    /** <summary>Whether it is typing that goes on after one command of Normal mode (Ctrl-O).</summary> */
    public bool IsAfterCommand { get; init; }

    /** <summary>The count it was made with; null for none.</summary> */
    public int? Count { get; init; }

    /** <summary>Whether it may find nothing to change without failing, as x does on an empty line.</summary> */
    public bool MayBeEmpty { get; init; }

    /** <summary>The register it uses; null for none named.</summary> */
    public char? Register { get; init; }

    /** <summary>What was typed, in order.</summary> */
    public IReadOnlyList<EditorAction> Typed { get; init; } = [];
}

/**
* <summary>
* A stay in Insert or Replace mode.
* </summary>
* <param name="change">The change that started it.</param>
* <param name="from">Where the cursor was then.</param>
* <param name="moved">Whether the cursor counts as moved, as after a command of Normal mode (Ctrl-O).</param>
*/
internal sealed class VimTyping(VimChange change, int from, bool moved = false)
{
    /** <summary>Whether anything was typed.</summary> */
    private bool _typedAny;

    /** <summary>Whether the cursor moved since the last thing typed.</summary> */
    private bool _movedLast;

    /** <summary>The change that started it.</summary> */
    public VimChange Change { get; } = change;

    /** <summary>What was typed since it started, or since the cursor last moved.</summary> */
    public List<EditorAction> Typed { get; } = [];

    /** <summary>The text each character typed over since then replaced, the last on top, with the length of what was typed.</summary> */
    public Stack<(int Length, string Replaced)> TypedOver { get; } = new();

    /** <summary>Whether the cursor moved: the change is then only what was typed after that, as in Vim.</summary> */
    public bool Moved { get; private set; } = moved;

    /** <summary>Where typing started: Ctrl-W and Ctrl-U stop there once.</summary> */
    public int From { get; private set; } = from;

    /**
    * <summary>
    * Notes something the user did in the editor.
    * </summary>
    * <param name="action">What it is.</param>
    * <param name="text">The text before it.</param>
    * <param name="cursor">Where the cursor is before it.</param>
    */
    public void Note(EditorAction action, ITextSnapshot text, int cursor)
    {
        if (action.Kind == EditorActionKind.Move)
        {
            NoteMove();
            return;
        }

        // Typing further on in what was typed still belongs to it, as in Vim
        bool goesOn = !_movedLast || (_typedAny && cursor > From && TextMotions.LineStart(text, cursor) <= From);
        From = goesOn ? Math.Min(From, cursor) : cursor;
        _movedLast = false;
        _typedAny = true;
        Typed.Add(action);
        if (action.Kind != EditorActionKind.Overtype)
        {
            TypedOver.Clear();
        }
    }

    /**
    * <summary>
    * Moves where typing started with an edit elsewhere, such as an import a completion adds.
    * </summary>
    * <param name="changes">The edit.</param>
    */
    public void Follow(TextChangeSet changes)
    {
        From = changes.MapOffset(From, OffsetBias.After);
    }

    /**
    * <summary>
    * Notes that the cursor moved.
    * </summary>
    */
    public void NoteMove()
    {
        Moved = true;
        _movedLast = true;
        Typed.Clear();
        TypedOver.Clear();
    }
}

/**
* Editor.Clipboard.cs
* Author: Eric Hooks, 2026
* Purpose: The text an editor copies and cuts, and how it pastes, as VS Code does: the selected
* text, or without any, the cursors' lines whole; a copy of whole lines pastes as lines above
* the cursor's line, and text with a line for each cursor pastes one line at each. Reading
* and writing the clipboard is ClipboardCommands' work.
*/

using System.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Editors;

/**
* <summary>
* The clipboard part of the <see cref="Editor"/>.
* </summary>
*/
public sealed partial class Editor
{
    /**
    * <summary>
    * Gets the text to copy: the selected text, the selections joined by line breaks in the
    * order of the text; without any selected text, each cursor's line, whole, with its line
    * break. Ends selection mode and keeps the selections, as nano does with its mark; a Visual
    * selection stays one.
    * </summary>
    * <param name="wholeLines">True when the text is the cursors' whole lines.</param>
    * <returns>The text.</returns>
    */
    public string Copy(out bool wholeLines)
    {
        ThrowIfDisposed();
        if (!IsVisual)
        {
            StopSelecting();
        }

        return Copied(Text, CoveredSelections.Selections, out wholeLines);
    }

    /**
    * <summary>
    * Gets the text to copy, as <see cref="Copy"/> does, and deletes it as one undo step:
    * the selected text, or the cursors' lines, the cursor going to the start of the line
    * that takes their place.
    * </summary>
    * <param name="wholeLines">True when the text is the cursors' whole lines.</param>
    * <returns>The text cut.</returns>
    */
    public string Cut(out bool wholeLines)
    {
        ThrowIfDisposed();
        ITextSnapshot text = Text;
        string copied = Copied(text, CoveredSelections.Selections, out wholeLines);
        bool isLines = wholeLines;
        Update(() =>
        {
            CoverSelections();
            Delete(text, isLines);
        });
        return copied;
    }

    /**
    * <summary>
    * Deletes the text cut.
    * </summary>
    * <param name="text">The text it is in.</param>
    * <param name="wholeLines">True to delete the cursors' lines, false for the selected text.</param>
    */
    private void Delete(ITextSnapshot text, bool wholeLines)
    {
        if (!wholeLines)
        {
            Replace((_, selection) => selection.Start == selection.End ? null : new TextEdit(selection.Start, selection.End - selection.Start, string.Empty), mergeKey: null);
            return;
        }

        // Each run of neighboring lines goes as one edit, with the line break after it, or at
        // the end of the text the one before it, so no empty line is left behind
        IReadOnlyList<Selection> selections = Selections.Selections;
        int[] lines = [.. selections.Select(selection => text.GetPosition(selection.Active).Line)];
        List<TextEdit> edits = [];
        Dictionary<int, int> cursorAfter = [];
        foreach ((int first, int last) in Runs(lines.Distinct().Order()))
        {
            int start = text.GetLineStart(first);
            int cursor = start;
            int end;
            if (last < text.LineCount - 1)
            {
                end = text.GetLineStart(last + 1);
            }
            else
            {
                end = text.Length;
                if (first > 0)
                {
                    cursor = text.GetLineStart(first - 1);
                    start--;
                }
            }

            if (end > start)
            {
                edits.Add(new TextEdit(start, end - start, string.Empty));
            }

            for (int line = first; line <= last; line++)
            {
                cursorAfter[line] = cursor;
            }
        }

        Apply(edits, [.. lines.Select(line => (int?)cursorAfter[line])], mergeKey: null);
    }

    /**
    * <summary>
    * Pastes text as one undo step. A copy of whole lines (<paramref name="wholeLines"/>)
    * goes in above each cursor's line, the cursor staying where it is in its line, unless
    * text is selected; text with as many lines as there are cursors (and more than one)
    * puts one line at each; otherwise the text replaces each selection.
    * </summary>
    * <param name="text">The text, its line breaks any of "\r\n", "\r", and "\n".</param>
    * <param name="wholeLines">True when the text is a copy of whole lines, as <see cref="Copy"/> makes without a selection.</param>
    */
    public void Paste(string text, bool wholeLines = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        ThrowIfDisposed();
        if (text.Length == 0)
        {
            return;
        }

        using ActionChange change = Act(wholeLines ? EditorActionKind.PasteLines : EditorActionKind.Paste, text);
        string pasted = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        IReadOnlyList<Selection> selections = Selections.Selections;
        if (wholeLines && selections.All(selection => selection.Start == selection.End))
        {
            ITextSnapshot snapshot = Text;
            List<TextEdit> edits = [];
            HashSet<int> lines = [];
            foreach (Selection selection in selections)
            {
                int line = snapshot.GetPosition(selection.Active).Line;
                if (lines.Add(line))
                {
                    edits.Add(new TextEdit(snapshot.GetLineStart(line), 0, pasted.EndsWith('\n') ? pasted : pasted + "\n"));
                }
            }

            Apply(edits, [.. selections.Select(selection => (int?)selection.Active)], mergeKey: null);
            return;
        }

        string[] parts = (pasted.EndsWith('\n') ? pasted[..^1] : pasted).Split('\n');
        if (selections.Count > 1 && parts.Length == selections.Count)
        {
            int index = 0;
            Replace((_, selection) => new TextEdit(selection.Start, selection.End - selection.Start, parts[index++]), mergeKey: null);
            return;
        }

        Replace((_, selection) => new TextEdit(selection.Start, selection.End - selection.Start, pasted), mergeKey: null);
    }

    /**
    * <summary>
    * Gets the text to copy, as described for <see cref="Copy"/>.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="selections">What is selected in it.</param>
    * <param name="wholeLines">True when the text is the cursors' whole lines.</param>
    * <returns>The text to copy.</returns>
    */
    private static string Copied(ITextSnapshot text, IReadOnlyList<Selection> selections, out bool wholeLines)
    {
        wholeLines = selections.All(selection => selection.Start == selection.End);
        if (!wholeLines)
        {
            return string.Join('\n', selections.Where(selection => selection.Start != selection.End).Select(selection => text.GetText(selection.Start, selection.End - selection.Start)));
        }

        StringBuilder copied = new();
        foreach (int line in selections.Select(selection => text.GetPosition(selection.Active).Line).Distinct())
        {
            copied.Append(text.GetLineText(line)).Append('\n');
        }

        return copied.ToString();
    }

    /**
    * <summary>
    * Groups line numbers into runs of neighbors.
    * </summary>
    * <param name="lines">The lines, in order, each once.</param>
    * <returns>Each run's first and last line.</returns>
    */
    private static IEnumerable<(int First, int Last)> Runs(IEnumerable<int> lines)
    {
        int? first = null;
        int last = 0;
        foreach (int line in lines)
        {
            if (first is not null && line == last + 1)
            {
                last = line;
                continue;
            }

            if (first is { } start)
            {
                yield return (start, last);
            }

            first = line;
            last = line;
        }

        if (first is { } end)
        {
            yield return (end, last);
        }
    }
}

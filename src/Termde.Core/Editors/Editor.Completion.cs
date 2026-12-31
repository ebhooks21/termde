/**
* Editor.Completion.cs
* Author: Eric Hooks, 2026
* Purpose: Puts a completion in the text, at every cursor, with what else it changes, such as
* the import it needs, which may only be known a moment later.
*/

using System.Globalization;
using Termde.Core.Text;
using Termde.Sdk.Configuration;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;

namespace Termde.Core.Editors;

/**
* <summary>
* The completing part of the <see cref="Editor"/>.
* </summary>
*/
public sealed partial class Editor
{
    /** <summary>The merge key of completing: what a completion changes elsewhere is undone with it.</summary> */
    private const string CompleteMergeKey = "complete";

    /** <summary>Raised when an edit changed text away from the cursors, which moved with it.</summary> */
    public event EventHandler<TextChangeSet>? EditedElsewhere;

    /**
    * <summary>
    * Reads a setting for the kind of file edited.
    * </summary>
    * <typeparam name="T">Its type.</typeparam>
    * <param name="setting">The setting.</param>
    * <returns>Its value.</returns>
    */
    public T GetSetting<T>(Setting<T> setting)
        where T : notnull
    {
        return _settings.GetValue(setting, Buffer.FileType);
    }

    /** <summary>What kind of text the primary cursor is in.</summary> */
    public SyntaxKind KindAtCursor => KindAt(Text, Selections.Primary.Active);

    /**
    * <summary>
    * Puts a completion in the place of what was typed, and the cursor after it. Other cursors
    * after the same text get it too. It is one undo step, apart from the typing before it.
    * </summary>
    * <param name="replaced">What it takes the place of, which the primary cursor is in or at the end of.</param>
    * <param name="text">The completion.</param>
    * <param name="others">What else changes, away from the cursor, in the text as it is; one that reaches into the completion is left out, and one right before it stays before it.</param>
    */
    public void Complete(TextSpan replaced, string text, IReadOnlyList<TextEdit> others)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(others);
        ThrowIfDisposed();
        ITextSnapshot before = Text;
        int cursor = Selections.Primary.Active;
        string typed = before.GetText(replaced.Offset, Math.Max(0, cursor - replaced.Offset));
        List<TextEdit> edits = [];
        List<Func<TextChangeSet, Selection>?> after = [];
        foreach (Selection selection in Selections.Selections)
        {
            int start = selection.Active - typed.Length;
            bool isPrimary = selection == Selections.Primary;
            if (!isPrimary && (!selection.IsCaret || start < (edits.Count > 0 ? edits[^1].End : 0) || before.GetText(start, typed.Length) != typed))
            {
                after.Add(null);
                continue;
            }

            TextEdit edit = isPrimary ? new TextEdit(replaced.Offset, replaced.Length, text) : new TextEdit(start, typed.Length, text);
            edits.Add(edit);
            after.Add(CaretAt(edit.End));
        }

        // As the user would have typed it, for Vim's . to do again
        bool goesOn = text.StartsWith(typed, StringComparison.Ordinal);
        _updating++;
        for (int back = goesOn ? 0 : new StringInfo(typed).LengthInTextElements; back > 0; back--)
        {
            Acting?.Invoke(this, new EditorAction(EditorActionKind.DeleteLeft));
        }

        Acting?.Invoke(this, new EditorAction(EditorActionKind.InsertText, goesOn ? text[typed.Length..] : text));
        Buffer.History.Break();
        TextChangeSet changes = Land(edits, after, CompleteMergeKey);
        EditElsewhere([.. others.Where(other => !edits.Exists(edit => other.Offset <= edit.End && other.End > edit.Offset)).Select(other => Moved(other, changes))]);
        EndUpdate();
    }

    /**
    * <summary>
    * Changes text away from the cursors, which stay where they are in it: in the undo step of
    * the completion just made, when nothing was done since.
    * </summary>
    * <param name="edits">The edits, in the text as it is; those that overlap one before are left out.</param>
    */
    public void EditElsewhere(IReadOnlyList<TextEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        ThrowIfDisposed();
        List<TextEdit> apart = [];
        foreach (TextEdit edit in edits.OrderBy(edit => edit.Offset))
        {
            if (apart.Count == 0 || edit.Offset >= apart[^1].End)
            {
                apart.Add(edit);
            }
        }

        if (apart.Count == 0)
        {
            return;
        }

        SelectionSet before = Selections;
        EditorOptions options = Options;
        Update(() =>
        {
            using UndoTransaction transaction = Buffer.History.Begin(before, CompleteMergeKey);
            TextChangeSet changes = Buffer.Text.Edit(apart);
            SelectionSet landed = new([.. before.Selections.Select(selection => selection.Map(changes))], before.PrimaryIndex);
            _tracker.Set(landed);
            transaction.Complete(landed);
            Reveal(options.ScrollOff, options);
            EditedElsewhere?.Invoke(this, changes);
        });
    }

    /**
    * <summary>
    * Moves an edit with others made before it.
    * </summary>
    * <param name="edit">The edit, in the text before them.</param>
    * <param name="changes">The others.</param>
    * <returns>The edit in the text after them.</returns>
    */
    private static TextEdit Moved(TextEdit edit, TextChangeSet changes)
    {
        return edit with { Offset = changes.MapOffset(edit.Offset, OffsetBias.Before) };
    }
}

/**
* Editor.Pairs.cs
* Author: Eric Hooks, 2026
* Purpose: Brackets and quotes typed in pairs, as VS Code types them: an opening bracket or a
* quote adds the character that closes it when the cursor is before a blank, the end of the
* line, or punctuation, and goes around selected text; a closing character the editor added
* is typed over rather than doubled, and Backspace between an empty pair it added deletes
* both. The editor remembers the closing characters it added until the cursors move. The
* pairs are those of the language's configuration, with the kinds of text each is not paired
* in, such as a quote in a string, which it ends; a file without one has the usual pairs.
*/

using Termde.Core.Languages;
using Termde.Sdk.Syntax;
using Termde.Sdk.Text;

namespace Termde.Core.Editors;

/**
* <summary>
* The bracket and quote pairs part of the <see cref="Editor"/>.
* </summary>
*/
public sealed partial class Editor
{
    /** <summary>The characters before which an opening bracket or quote adds its closing one: VS Code's default autoCloseBefore.</summary> */
    private const string CloseBefore = ";:.,=}])> \n\t";

    /** <summary>The pairs typed together in a file whose language names none.</summary> */
    private static readonly AutoClosingPair[] DefaultPairs =
    [
        new("(", ")", []), new("[", "]", []), new("{", "}", []), new("\"", "\"", []), new("'", "'", []), new("`", "`", []),
    ];

    /**
    * <summary>
    * The closing characters the editor added after the cursor, as offsets in <see cref="Text"/>,
    * kept through edits: typing one goes over it, and Backspace deletes it with its opening
    * character. Forgotten when the cursors move, or when the character is changed.
    * </summary>
    */
    private readonly List<int> _autoClosed = [];

    /**
    * <summary>
    * Types a character with help, when typing it at some cursor should do more than insert
    * it: an opening bracket or quote adds its closing one, or goes around the selected text;
    * a closing character the editor added is typed over; and a character that makes its line
    * one that goes back a level, such as a closing bracket at its start, takes it there
    * (<see cref="OutdentedLine"/>). Other cursors type the character as usual, in the same
    * step.
    * </summary>
    * <param name="typed">The character.</param>
    * <param name="options">The options in effect.</param>
    * <returns>True when it typed the character; false when no help applies, so it is typed as usual.</returns>
    */
    private bool TypeWithHelp(char typed, EditorOptions options)
    {
        ITextSnapshot text = Text;
        List<AutoClosingPair> pairs = [.. Pairs(options).Where(pair => pair.Open[^1] == typed)];
        string? surrounding = SurroundingClose(typed, options);
        bool outdents = CanOutdent(typed, options);
        if (pairs.Count == 0 && surrounding is null && _autoClosed.Count == 0 && !outdents)
        {
            return false;
        }

        string character = typed.ToString();
        List<TextEdit> edits = [];
        List<Func<TextChangeSet, Selection>?> after = [];
        List<int> closed = [];
        List<int> typedOver = [];
        bool helped = false;
        int previousEnd = 0;
        foreach (Selection selection in Selections.Selections)
        {
            int start = selection.Start;
            int end = selection.End;
            int caret = selection.Active;
            if (!selection.IsCaret && surrounding is not null)
            {
                // The pair goes around the text, which stays selected
                edits.Add(TextEdit.Insert(start, character));
                edits.Add(TextEdit.Insert(end, surrounding));
                bool forward = selection.Anchor <= selection.Active;
                after.Add(changes =>
                {
                    int inner = changes.MapOffset(start, OffsetBias.After);
                    int innerEnd = changes.MapOffset(end, OffsetBias.Before);
                    return forward ? new Selection(inner, innerEnd) : new Selection(innerEnd, inner);
                });
                helped = true;
            }
            else if (selection.IsCaret && TypesOver(text, caret, typed))
            {
                typedOver.Add(caret);
                after.Add(changes => Selection.Caret(changes.MapOffset(caret + 1, OffsetBias.Before)));
                helped = true;
            }
            else if (selection.IsCaret && ClosingHere(text, caret, pairs) is { Length: > 0 } closing)
            {
                edits.Add(TextEdit.Insert(caret, character + closing));
                if (closing.Length == 1)
                {
                    closed.Add(caret);
                }

                after.Add(changes => Selection.Caret(changes.MapOffset(caret, OffsetBias.Before) + 1));
                helped = true;
            }
            else if (selection.IsCaret && outdents && LineStartOf(text, caret) >= previousEnd && OutdentedLine(text, caret, typed, options) is { } line)
            {
                int lineStart = LineStartOf(text, caret);
                edits.Add(new TextEdit(lineStart, caret - lineStart, line));
                after.Add(CaretAt(caret));
                helped = true;
            }
            else
            {
                edits.Add(new TextEdit(start, end - start, character));
                after.Add(CaretAt(end));
            }

            previousEnd = edits.Count > 0 ? edits[^1].End : previousEnd;
        }

        if (!helped)
        {
            return false;
        }

        // The closing characters typed over are used up; those added are remembered
        _autoClosed.RemoveAll(typedOver.Contains);
        TextChangeSet changes = Land(edits, after, TypeMergeKey);
        foreach (int caret in closed)
        {
            _autoClosed.Add(changes.MapOffset(caret, OffsetBias.Before) + 1);
        }

        return true;
    }

    /**
    * <summary>
    * The edit Backspace makes at a caret between an empty pair the editor added: deleting
    * both characters.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="caret">The caret.</param>
    * <returns>The edit; null when the caret is not between such a pair.</returns>
    */
    private TextEdit? DeletingPair(ITextSnapshot text, int caret)
    {
        return caret > 0 && caret < text.Length && _autoClosed.Contains(caret) && IsPair(text[caret - 1], text[caret])
            ? new TextEdit(caret - 1, 2, string.Empty)
            : null;
    }

    /**
    * <summary>
    * Keeps the closing characters the editor added in step with an edit of the text, from
    * anywhere: each moves with the text around it, and one the edit changed is forgotten.
    * </summary>
    * <param name="changes">The edit.</param>
    */
    private void FollowAutoClosed(TextChangeSet changes)
    {
        for (int index = _autoClosed.Count - 1; index >= 0; index--)
        {
            int offset = _autoClosed[index];
            int moved = changes.MapOffset(offset, OffsetBias.After);
            if (offset < changes.Before.Length && moved < changes.After.Length && changes.After[moved] == changes.Before[offset])
            {
                _autoClosed[index] = moved;
            }
            else
            {
                _autoClosed.RemoveAt(index);
            }
        }
    }

    /**
    * <summary>
    * The pairs typed together, by the language and the settings.
    * </summary>
    * <param name="options">The options in effect.</param>
    * <returns>The pairs.</returns>
    */
    private IEnumerable<AutoClosingPair> Pairs(EditorOptions options)
    {
        IReadOnlyList<AutoClosingPair> pairs = Buffer.Language is { AutoClosingPairs.Count: > 0 } language ? language.AutoClosingPairs : DefaultPairs;
        return pairs.Where(pair => pair.Open.Length > 0 && (pair.IsQuote ? options.AutoCloseQuotes : options.AutoCloseBrackets));
    }

    /**
    * <summary>
    * What goes after selected text when a character is typed that goes around it.
    * </summary>
    * <param name="typed">The character.</param>
    * <param name="options">The options in effect.</param>
    * <returns>The closing string; null when the character replaces the text, as others do.</returns>
    */
    private string? SurroundingClose(char typed, EditorOptions options)
    {
        if (!(IsQuote(typed) ? options.AutoCloseQuotes : options.AutoCloseBrackets))
        {
            return null;
        }

        string open = typed.ToString();
        return Buffer.Language is { SurroundingPairs.Count: > 0 } language
            ? language.SurroundingPairs.FirstOrDefault(pair => pair.Open == open)?.Close
            : DefaultPairs.FirstOrDefault(pair => pair.Open == open)?.Close;
    }

    /**
    * <summary>
    * Whether typing a character at a caret goes over a closing character the editor added:
    * the same one, but not a quote after a backslash, which is part of the string.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="caret">The caret.</param>
    * <param name="typed">The character.</param>
    * <returns>True when it does.</returns>
    */
    private bool TypesOver(ITextSnapshot text, int caret, char typed)
    {
        return _autoClosed.Contains(caret) && caret < text.Length && text[caret] == typed
            && !(IsQuote(typed) && caret > 0 && text[caret - 1] == '\\');
    }

    /**
    * <summary>
    * What typing the last character of a pair's opening string at a caret adds after it: the
    * closing string of the longest pair the text before the caret completes, when the caret
    * is at the end of the text, or before a blank, a line break, or punctuation that may
    * follow a value; not in a kind of text the pair leaves out; and for a quote, not right
    * after a letter, a digit, an underscore, or the same quote, where it more likely ends a
    * word ("don't") or a string. When a shorter pair already closed there, as a comment's has when
    * a documentation comment's start is typed, only what its closing string lacks is added.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="caret">The caret.</param>
    * <param name="pairs">The pairs whose opening string ends with the character typed.</param>
    * <returns>What to add; null or empty for nothing.</returns>
    */
    private string? ClosingHere(ITextSnapshot text, int caret, List<AutoClosingPair> pairs)
    {
        AutoClosingPair? pair = pairs.Where(pair => IsBefore(text, caret, pair.Open[..^1])).MaxBy(pair => pair.Open.Length);
        if (pair is null)
        {
            return null;
        }

        string closing = pair.Close;
        AutoClosingPair? closed = pair.Open.Length == 1 ? null : Pairs(Options).FirstOrDefault(
            other => other.Open.Length < pair.Open.Length && pair.Open.StartsWith(other.Open, StringComparison.Ordinal)
                && closing.EndsWith(other.Close, StringComparison.Ordinal) && IsAt(text, caret, other.Close));
        if (closed is not null)
        {
            closing = closing[..^closed.Close.Length];
        }
        else if (caret < text.Length && text[caret] != '\n' && !(Buffer.Language?.AutoCloseBefore ?? CloseBefore).Contains(text[caret], StringComparison.Ordinal))
        {
            return null;
        }

        int before = caret - pair.Open.Length;
        if (pair.IsQuote && before >= 0 && (char.IsLetterOrDigit(text[before]) || text[before] == '_' || text[before] == pair.Close[0]))
        {
            return null;
        }

        return pair.NotIn.Count > 0 && pair.NotIn.Contains(KindAt(text, caret)) ? null : closing;
    }

    /**
    * <summary>
    * What kind of text a character typed at a caret would be in.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="caret">The caret.</param>
    * <returns>The kind; <see cref="SyntaxKind.Other"/> when nothing tells.</returns>
    */
    private SyntaxKind KindAt(ITextSnapshot text, int caret)
    {
        TextPosition position = text.GetPosition(caret);
        return CurrentHighlighter?.GetKindAt(position.Line, position.Column) ?? SyntaxKind.Other;
    }

    /**
    * <summary>
    * Whether two characters next to each other are an empty pair: the end of an opening
    * string and its closing character.
    * </summary>
    * <param name="opening">The first.</param>
    * <param name="closing">The second.</param>
    * <returns>True when they are.</returns>
    */
    private bool IsPair(char opening, char closing)
    {
        return Pairs(Options).Any(pair => pair.Open[^1] == opening && pair.Close.Length == 1 && pair.Close[0] == closing);
    }

    /**
    * <summary>
    * Whether the text before an offset ends with a string.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <param name="expected">The string.</param>
    * <returns>True when it does.</returns>
    */
    private static bool IsBefore(ITextSnapshot text, int offset, string expected)
    {
        return offset >= expected.Length && IsAt(text, offset - expected.Length, expected);
    }

    /**
    * <summary>
    * Whether a string is in the text at an offset.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The offset.</param>
    * <param name="expected">The string.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsAt(ITextSnapshot text, int offset, string expected)
    {
        return offset + expected.Length <= text.Length && text.GetText(offset, expected.Length) == expected;
    }

    /**
    * <summary>
    * Whether a character is a quote, whose pair <c>editor.auto-close-quotes</c> turns on.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsQuote(char character)
    {
        return character is '"' or '\'' or '`';
    }
}

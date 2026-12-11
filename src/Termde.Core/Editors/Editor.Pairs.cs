/**
* Editor.Pairs.cs
* Author: Eric Hooks, 2026
* Purpose: Brackets and quotes typed in pairs, as VS Code types them: an opening bracket or a
* quote adds the character that closes it when the cursor is before a blank, the end of the
* line, or punctuation, and goes around selected text; a closing character the editor added
* is typed over rather than doubled, and Backspace between an empty pair it added deletes
* both. The editor remembers the closing characters it added until the cursors move. Pairs
* of each language, and knowing strings and comments, come with Phase 6's languages.
*/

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
    * a closing character the editor added is typed over; and with <see cref="AutoIndent.Brackets"/>
    * a closing bracket typed at the start of a line takes the indentation it closes. Other
    * cursors type the character as usual, in the same step.
    * </summary>
    * <param name="typed">The character.</param>
    * <param name="options">The options in effect.</param>
    * <returns>True when it typed the character; false when no help applies, so it is typed as usual.</returns>
    */
    private bool TypeWithHelp(char typed, EditorOptions options)
    {
        bool pairs = (options.AutoCloseBrackets && IsOpeningBracket(typed)) || (options.AutoCloseQuotes && IsQuote(typed));
        bool typesOver = _autoClosed.Count > 0 && (IsClosingBracket(typed) || IsQuote(typed));
        bool outdents = options.AutoIndent == AutoIndent.Brackets && IsClosingBracket(typed);
        if (!pairs && !typesOver && !outdents)
        {
            return false;
        }

        ITextSnapshot text = Text;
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
            if (!selection.IsCaret && pairs)
            {
                // The pair goes around the text, which stays selected
                edits.Add(TextEdit.Insert(start, character));
                edits.Add(TextEdit.Insert(end, ClosingOf(typed).ToString()));
                bool forward = selection.Anchor <= selection.Active;
                after.Add(changes =>
                {
                    int inner = changes.MapOffset(start, OffsetBias.After);
                    int innerEnd = changes.MapOffset(end, OffsetBias.Before);
                    return forward ? new Selection(inner, innerEnd) : new Selection(innerEnd, inner);
                });
                helped = true;
            }
            else if (selection.IsCaret && _autoClosed.Contains(caret) && caret < text.Length && text[caret] == typed)
            {
                typedOver.Add(caret);
                after.Add(changes => Selection.Caret(changes.MapOffset(caret + 1, OffsetBias.Before)));
                helped = true;
            }
            else if (selection.IsCaret && pairs && ClosesHere(text, caret, typed))
            {
                edits.Add(TextEdit.Insert(caret, character + ClosingOf(typed)));
                closed.Add(caret);
                after.Add(changes => Selection.Caret(changes.MapOffset(caret, OffsetBias.Before) + 1));
                helped = true;
            }
            else if (selection.IsCaret && outdents && OutdentedIndentation(text, caret, options) is { } indentation && LineStartOf(text, caret) >= previousEnd)
            {
                int lineStart = LineStartOf(text, caret);
                edits.Add(new TextEdit(lineStart, caret - lineStart, indentation + character));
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
        return caret > 0 && caret < text.Length && _autoClosed.Contains(caret) && IsPairOpening(text[caret - 1]) && ClosingOf(text[caret - 1]) == text[caret]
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
    * Whether typing an opening bracket or quote at a caret adds its closing one: when the
    * caret is at the end of the text, or before a blank, a line break, or punctuation that
    * may follow a value; and for a quote, not right after a letter, a digit, an underscore,
    * or the same quote, where it more likely ends a word ("don't") or a string.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="caret">The caret.</param>
    * <param name="typed">The opening bracket or quote.</param>
    * <returns>True when it does.</returns>
    */
    private static bool ClosesHere(ITextSnapshot text, int caret, char typed)
    {
        if (caret < text.Length && !CloseBefore.Contains(text[caret], StringComparison.Ordinal))
        {
            return false;
        }

        if (IsQuote(typed) && caret > 0)
        {
            char previous = text[caret - 1];
            return !char.IsLetterOrDigit(previous) && previous != '_' && previous != typed;
        }

        return true;
    }

    /**
    * <summary>
    * The character that closes an opening bracket or a quote.
    * </summary>
    * <param name="opening">The opening bracket or quote.</param>
    * <returns>The closing character; the character itself for a quote.</returns>
    */
    private static char ClosingOf(char opening)
    {
        return opening switch
        {
            '(' => ')',
            '[' => ']',
            '{' => '}',
            _ => opening,
        };
    }

    /**
    * <summary>
    * Whether a character opens a pair: an opening bracket or a quote.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>True when it does.</returns>
    */
    private static bool IsPairOpening(char character)
    {
        return IsOpeningBracket(character) || IsQuote(character);
    }

    /**
    * <summary>
    * Whether a character is an opening bracket: (, [, or {.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsOpeningBracket(char character)
    {
        return character is '(' or '[' or '{';
    }

    /**
    * <summary>
    * Whether a character is a closing bracket: ), ], or }.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsClosingBracket(char character)
    {
        return character is ')' or ']' or '}';
    }

    /**
    * <summary>
    * Whether a character is a quote that pairs: a double quote, a single quote, or a backtick.
    * </summary>
    * <param name="character">The character.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsQuote(char character)
    {
        return character is '"' or '\'' or '`';
    }
}

/**
* VimEngine.Search.cs
* Author: Eric Hooks, 2026
* Purpose: The search part of the Vim engine: the line where a pattern is typed, which shows
* its first match meanwhile, the searches themselves and their repeats, the word at the
* cursor, and the marked matches.
*/
using System.Text;
using System.Text.RegularExpressions;
using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Core.Views;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Vim;

/**
* <summary>
* An edit of the line a search is typed in.
* </summary>
*/
public enum VimLineEdit
{
    /** <summary>The cursor a character left.</summary> */
    Left,

    /** <summary>The cursor a character right.</summary> */
    Right,

    /** <summary>The cursor to the start.</summary> */
    Start,

    /** <summary>The cursor to the end.</summary> */
    End,

    /** <summary>The character after the cursor deleted.</summary> */
    DeleteRight,

    /** <summary>The word before the cursor deleted.</summary> */
    DeleteWord,

    /** <summary>Everything before the cursor deleted.</summary> */
    DeleteToStart,
}

/**
* <summary>
* The part of the <see cref="VimEngine"/> that searches.
* </summary>
*/
public sealed partial class VimEngine
{
    /** <summary>What the command line says when a search goes around forward.</summary> */
    private const string WrappedForward = "search hit BOTTOM, continuing at TOP";

    /** <summary>What it says when one goes around back.</summary> */
    private const string WrappedBack = "search hit TOP, continuing at BOTTOM";

    /**
    * <summary>
    * A search being typed, and what the editor showed before it.
    * </summary>
    * <param name="Backward">Whether it goes to the text's start (?).</param>
    * <param name="Field">What is typed.</param>
    * <param name="Text">The editor's text.</param>
    * <param name="Selections">The editor's selections.</param>
    * <param name="IsVisual">Whether they are of a Visual mode.</param>
    * <param name="View">Where the editor was scrolled to: its top line, that line's row, and its left cell.</param>
    */
    private sealed record SearchLine(bool Backward, TextField Field, ITextSnapshot Text, SelectionSet Selections, bool IsVisual, (int Line, int Row, int Cell) View)
    {
        /** <summary>How many matches on from the first one it shows; negative for back.</summary> */
        public int Further { get; set; }

        /** <summary>What the command line shows before the text.</summary> */
        public string Prompt => PromptOf(Backward);
    }

    /** <summary>What was searched for before.</summary> */
    private readonly InputHistory _searches = new();

    /** <summary>The search being typed; null for none.</summary> */
    private SearchLine? _line;

    /** <summary>The last search, which n and N repeat; null before the first.</summary> */
    private VimSearch? _search;

    /** <summary>The pattern last made ready.</summary> */
    private VimPattern? _pattern;

    /** <summary>What the editor marks; null for nothing.</summary> */
    private VimHighlight? _highlight;

    /** <summary>Whether the matches of the last search are marked, when no other is typed and the settings do not leave it out.</summary> */
    private bool _marksLast;

    /** <summary>What the command line says; null for nothing.</summary> */
    private StyledLine? _message;

    /** <summary>The text last searched, which is a string only for that: it goes when memory is needed.</summary> */
    private (WeakReference<ITextSnapshot> Snapshot, WeakReference<string> Text)? _searched;

    /**
    * <summary>
    * Opens the line for a search. The command goes on with what is found once Enter is pressed.
    * </summary>
    * <param name="backward">Whether to search to the text's start (?).</param>
    */
    public void Search(bool backward)
    {
        Act(editor =>
        {
            if (!VimModes.IsTyping(_mode))
            {
                _message = null;
                _searches.Reset();
                _line = new SearchLine(backward, new TextField(), editor.Text, editor.Selections, editor.IsVisual, (editor.TopLine, editor.TopRow, editor.LeftCell));
            }
        });
    }

    /**
    * <summary>
    * Searches for what was typed, from where the cursor was, and closes the line.
    * </summary>
    */
    public void AcceptSearch()
    {
        if (CloseLine() is not { } line)
        {
            return;
        }

        string typed = line.Field.Text;
        _searches.Add(typed);
        List<VimSearch> searches = VimSearch.Read(typed, line.Backward, out string? error);
        VimSearchOffset? offset = searches[^1].Offset ?? _search?.Offset;
        int further = line.Further;
        Move(new VimMotion("vim.search", "Search", VimMotionKind.Exclusive, [], query =>
        {
            if (error is not null)
            {
                Say(error, StyleTokens.Error);
                return null;
            }

            return Run(searches, query, further, isRepeat: false);
        })
        {
            IsJump = true,
            KeepsNumbered = offset is not { IsLine: true },
        });
    }

    /**
    * <summary>
    * Closes the line without searching, and puts the cursor and the view back; the command it
    * was for is dropped, and a Visual selection stays.
    * </summary>
    */
    public void CancelSearch()
    {
        if (CloseLine() is not null)
        {
            Command((_, _) => { });
        }
    }

    /**
    * <summary>
    * Edits the line, and shows what it finds now.
    * </summary>
    * <param name="edit">The edit.</param>
    */
    public void EditSearch(VimLineEdit edit)
    {
        EditLine(field => edit switch
        {
            VimLineEdit.Left => field.Move(right: false),
            VimLineEdit.Right => field.Move(right: true),
            VimLineEdit.Start => field.MoveToEdge(end: false),
            VimLineEdit.End => field.MoveToEdge(end: true),
            VimLineEdit.DeleteRight => field.Delete(after: true),
            VimLineEdit.DeleteWord => field.DeleteWordBefore(),
            _ => field.DeleteToStart(),
        });
    }

    /**
    * <summary>
    * Deletes the character before the line's cursor; in an empty line, closes it.
    * </summary>
    */
    public void BackInSearch()
    {
        if (_line is { Field.Text.Length: 0 })
        {
            CancelSearch();
            return;
        }

        EditLine(field => field.Delete(after: false));
    }

    /**
    * <summary>
    * Shows an older or a newer search that starts as the typed one does.
    * </summary>
    * <param name="older">True for an older one.</param>
    */
    public void StepSearches(bool older)
    {
        if (_line is { } line && _searches.Step(older, line.Field.Text) is { } text)
        {
            line.Field.SetText(text);
            line.Further = 0;
            ShowFound(line);
        }
    }

    /**
    * <summary>
    * Shows the match after or before the one shown, while the search is typed; Enter goes there.
    * </summary>
    * <param name="back">True for the one before.</param>
    */
    public void StepFound(bool back)
    {
        if (_line is { } line)
        {
            line.Further += back == line.Backward ? 1 : -1;
            ShowFound(line);
        }
    }

    /**
    * <summary>
    * Repeats the last search, with its offset.
    * </summary>
    * <param name="opposite">Whether to go the other way (N).</param>
    */
    public void SearchAgain(bool opposite)
    {
        Move(new VimMotion(
            "vim.searchAgain",
            "Search Again",
            VimMotionKind.Exclusive,
            [],
            query => Run([new VimSearch(string.Empty, _search is { } last && last.Backward != opposite)], query, 0, isRepeat: true))
        {
            IsJump = true,
            KeepsNumbered = _search?.Offset is not { IsLine: true },
        });
    }

    /**
    * <summary>
    * Searches for the word at the cursor, or the first one after it in the line, or else for
    * the other characters there.
    * </summary>
    * <param name="backward">Whether to search to the text's start.</param>
    * <param name="whole">Whether to find it only as a whole word.</param>
    */
    public void SearchWord(bool backward, bool whole)
    {
        Move(new VimMotion("vim.searchWord", "Search for Word", VimMotionKind.Exclusive, [], query =>
        {
            if (WordAt(query.Text, query.Cursor) is not { } word)
            {
                Say("No text under the cursor", StyleTokens.Error);
                return null;
            }

            string text = query.Text.GetText(word.Offset, word.Length);
            string pattern = VimPatternReader.Escape(text, backward ? '?' : '/');
            if (whole && IsWordAt(query.Text, word.Offset))
            {
                pattern = $@"\<{pattern}\>";
            }

            _searches.Add(pattern);
            return Run([new VimSearch(pattern, backward, default(VimSearchOffset), IgnoresSmartCase: true)], query with { Cursor = word.Offset }, 0, isRepeat: false);
        })
        {
            IsJump = true,
            KeepsNumbered = true,
        });
    }

    /**
    * <summary>
    * What the command line shows before a search.
    * </summary>
    * <param name="backward">Whether it goes to the text's start.</param>
    * <returns>The key that starts it.</returns>
    */
    private static string PromptOf(bool backward)
    {
        return backward ? "?" : "/";
    }

    /**
    * <summary>
    * The word at a place, or the first one after it in the line, or else the run of other
    * characters that are not blank.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The place.</param>
    * <returns>The word; null when the rest of the line is blank.</returns>
    */
    private static TextSpan? WordAt(ITextSnapshot text, int offset)
    {
        int lineStart = TextMotions.LineStart(text, offset);
        int lineEnd = TextMotions.LineEnd(text, offset);
        foreach (bool isWord in (ReadOnlySpan<bool>)[true, false])
        {
            bool Belongs(int at)
            {
                return isWord ? IsWordAt(text, at) : text[at] is not (' ' or '\t') && !IsWordAt(text, at);
            }

            int start = offset;
            while (start < lineEnd && !Belongs(start))
            {
                start = TextMotions.NextClusterBoundary(text, start);
            }

            if (start == lineEnd)
            {
                continue;
            }

            int end = start;
            while (end < lineEnd && Belongs(end))
            {
                end = TextMotions.NextClusterBoundary(text, end);
            }

            while (start > lineStart && Belongs(TextMotions.PreviousClusterBoundary(text, start)))
            {
                start = TextMotions.PreviousClusterBoundary(text, start);
            }

            return TextSpan.FromBounds(start, end);
        }

        return null;
    }

    /**
    * <summary>
    * Whether a word's character is at a place.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="offset">The place, before the line's end.</param>
    * <returns>True when it is.</returns>
    */
    private static bool IsWordAt(ITextSnapshot text, int offset)
    {
        return Rune.TryGetRuneAt(text.GetText(offset, TextMotions.NextClusterBoundary(text, offset) - offset), 0, out Rune rune) && WordMotions.IsWordCharacter(rune);
    }

    /**
    * <summary>
    * Runs searches from the cursor, marks the matches of the last one, and says what came of it.
    * </summary>
    * <param name="searches">The searches.</param>
    * <param name="query">Where from, and the count, which is each one's.</param>
    * <param name="further">How many matches on from the one the last finds.</param>
    * <param name="isRepeat">Whether it repeats the last search, which goes on when it would stay.</param>
    * <returns>Where to; null when one found nothing.</returns>
    */
    private VimTarget? Run(List<VimSearch> searches, VimMotionQuery query, int further, bool isRepeat)
    {
        VimTarget? target = null;
        int cursor = query.Cursor;
        bool wrapped = false;
        for (int index = 0; index < searches.Count; index++)
        {
            if (Complete(searches[index]) is not { } search)
            {
                Say("No previous search pattern", StyleTokens.Error);
                return null;
            }

            // N goes the other way once; after /one/;?two, n goes the way of the first
            _search = isRepeat ? _search : search with { Backward = searches[0].Backward };
            VimPattern pattern = PatternOf(search);
            Mark(pattern);
            VimSearchOffset offset = search.Offset ?? default;
            int count = query.Times + (index == searches.Count - 1 ? further : 0);
            try
            {
                string text = SearchedText(query.Text);
                (int Offset, TextSpan Match, bool Wrapped)? found = search.Locate(pattern, offset, query.Text, text, cursor, count, quick: false);
                if (isRepeat && !offset.IsLine && found is { Wrapped: false } stuck && stuck.Offset == cursor)
                {
                    // The offset led back to the cursor, where n would stay for good
                    found = search.Locate(pattern, offset, query.Text, text, cursor, count + 1, quick: false);
                }

                if (found is not { } place)
                {
                    Say(pattern.Error ?? $"Pattern not found: {search.Pattern}", StyleTokens.Error);
                    return null;
                }

                cursor = place.Offset;
                wrapped |= place.Wrapped;
                target = new VimTarget(WithinLine(query, cursor), Kind: offset.Kind);
            }
            catch (RegexMatchTimeoutException)
            {
                Say($"The search took too long: {search.Pattern}", StyleTokens.Error);
                return null;
            }
        }

        bool backward = searches[^1].Backward;
        if (wrapped)
        {
            Say(backward ? WrappedBack : WrappedForward, StyleTokens.Warning);
        }
        else
        {
            Say(PromptOf(backward) + _search?.Pattern, StyleTokens.Default);
        }

        return target;
    }

    /**
    * <summary>
    * Fills in what a search leaves to the last one: its pattern, and where it puts the cursor.
    * </summary>
    * <param name="search">The search.</param>
    * <returns>The search, complete; null when there was none before.</returns>
    */
    private VimSearch? Complete(VimSearch search)
    {
        VimSearch? last = _search;
        return search.Pattern.Length > 0 ? search
            : last is null ? null
            : last with { Backward = search.Backward, Offset = search.Offset ?? last.Offset };
    }

    /**
    * <summary>
    * Makes a search's pattern ready, unless it is already.
    * </summary>
    * <param name="search">The search.</param>
    * <returns>The pattern.</returns>
    */
    private VimPattern PatternOf(VimSearch search)
    {
        bool ignoresCase = _settings.GetValue(VimSettings.IgnoreCase)
            && (search.IgnoresSmartCase || !_settings.GetValue(VimSettings.SmartCase) || !VimPatternReader.HasCapital(search.Pattern));
        if (_pattern is not { } pattern || pattern.Text != search.Pattern || pattern.IgnoresCase != ignoresCase)
        {
            _pattern = pattern = new VimPattern(search.Pattern, ignoresCase);
        }

        return pattern;
    }

    /**
    * <summary>
    * A text as a string, to search it. It is kept for the next search while memory lasts.
    * </summary>
    * <param name="snapshot">The text.</param>
    * <returns>The string.</returns>
    */
    private string SearchedText(ITextSnapshot snapshot)
    {
        if (_searched is { } kept && kept.Snapshot.TryGetTarget(out ITextSnapshot? same) && ReferenceEquals(same, snapshot) && kept.Text.TryGetTarget(out string? text))
        {
            return text;
        }

        text = snapshot.GetText();
        _searched = (new WeakReference<ITextSnapshot>(snapshot), new WeakReference<string>(text));
        return text;
    }

    /**
    * <summary>
    * Says something in the command line, until the next command.
    * </summary>
    * <param name="text">What to say.</param>
    * <param name="style">Its style.</param>
    */
    private void Say(string text, string style)
    {
        _message = StyledLine.Plain(text, style);
    }

    /**
    * <summary>
    * Marks the matches of a pattern in the editor, unless the settings leave that out.
    * </summary>
    * <param name="pattern">The pattern.</param>
    */
    private void Mark(VimPattern pattern)
    {
        _marksLast = true;
        _highlight = _settings.GetValue(VimSettings.HighlightSearch) ? new VimHighlight(pattern) : null;
    }

    /**
    * <summary>
    * Marks the matches as the settings now say, when they were marked.
    * </summary>
    */
    private void MarkAgain()
    {
        if (_line is null)
        {
            MarkLast();
            _workbench.RefreshEditorInput();
        }
    }

    /**
    * <summary>
    * Edits the line a search is typed in, and shows what it finds now.
    * </summary>
    * <param name="edit">The edit; it says whether anything changed.</param>
    */
    private void EditLine(Func<TextField, bool> edit)
    {
        if (_line is { } line)
        {
            string before = line.Field.Text;
            edit(line.Field);
            if (line.Field.Text != before)
            {
                line.Further = 0;
                _searches.Reset();
            }

            ShowFound(line);
        }
    }

    /**
    * <summary>
    * Shows the match of the search being typed: the cursor, or the end of the Visual
    * selection, goes there, and all matches are marked. Without one, what was shown before
    * comes back. A macro's keys show only what they come to.
    * </summary>
    * <param name="line">The line.</param>
    */
    private void ShowFound(SearchLine line)
    {
        if (_player.IsPlaying || _workbench.TypingEditor is not { } editor || editor != _editor)
        {
            return;
        }

        _highlight = null;
        (int Offset, TextSpan Match, bool Wrapped)? found = null;
        if (line.Field.Text.Length > 0)
        {
            found = Preview(line);
        }

        Change(editor, () =>
        {
            PutBack(editor, line);
            if (found is { } place)
            {
                Place(editor, new VimTarget(place.Match.Offset));
            }
        });
        _workbench.RefreshEditorInput();
    }

    /**
    * <summary>
    * Finds what the search being typed finds, and marks it; what it is not yet, or cannot
    * be, says nothing.
    * </summary>
    * <param name="line">The line.</param>
    * <returns>Where it goes; null for nowhere.</returns>
    */
    private (int Offset, TextSpan Match, bool Wrapped)? Preview(SearchLine line)
    {
        List<VimSearch> searches = VimSearch.Read(line.Field.Text, line.Backward, out _);
        (int Offset, TextSpan Match, bool Wrapped)? found = null;
        int cursor = line.Selections.Primary.Active;
        try
        {
            for (int index = 0; index < searches.Count; index++)
            {
                if (Complete(searches[index]) is not { } search)
                {
                    return null;
                }

                VimPattern pattern = PatternOf(search);
                int count = (_input.Count ?? 1) + (index == searches.Count - 1 ? line.Further : 0);
                found = search.Locate(pattern, search.Offset ?? default, line.Text, SearchedText(line.Text), cursor, count, quick: true);
                if (found is not { } place)
                {
                    return null;
                }

                cursor = place.Offset;
                _highlight = new VimHighlight(pattern, place.Match);
            }
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }

        return found;
    }

    /**
    * <summary>
    * Closes the line, and puts back what the editor showed before it.
    * </summary>
    * <returns>The line; null when none was open.</returns>
    */
    private SearchLine? CloseLine()
    {
        if (_line is not { } line)
        {
            return null;
        }

        _line = null;
        MarkLast();
        if (_editor is { } editor && _workbench.Editors.Contains(editor))
        {
            Change(editor, () => PutBack(editor, line));
        }

        return line;
    }

    /**
    * <summary>
    * Marks what the last search found again, after the search typed since was dropped or the
    * settings changed.
    * </summary>
    */
    private void MarkLast()
    {
        _highlight = null;
        if (_marksLast && _search is { } search)
        {
            Mark(PatternOf(search));
        }
    }

    /**
    * <summary>
    * Puts back the cursor or the selection, and the view, as they were before a search was
    * typed, unless the text changed since.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="line">The line it was typed in.</param>
    */
    private static void PutBack(Editor editor, SearchLine line)
    {
        if (!ReferenceEquals(editor.Text, line.Text))
        {
            return;
        }

        if (line.IsVisual)
        {
            editor.SelectVisually(line.Selections.Primary);
        }
        else
        {
            editor.SetSelections(line.Selections);
        }

        editor.ScrollTo(line.View.Line, line.View.Row, line.View.Cell);
    }

    /**
    * <summary>
    * Changes what an editor shows, as the engine's own doing.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="change">The change.</param>
    */
    private void Change(Editor editor, Action change)
    {
        _busy = true;
        try
        {
            editor.Update(change);
        }
        finally
        {
            _busy = false;
        }

        _left = (editor.Selections, editor.Text);
    }
}

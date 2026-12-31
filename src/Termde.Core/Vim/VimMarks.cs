/**
* VimMarks.cs
* Author: Eric Hooks, 2026
* Purpose: Places Vim mode remembers: marks set with m, those it sets itself (the last change,
* the last selection, where Insert mode ended), and the jumps Ctrl-O and Ctrl-I go through.
* They follow the lines they are on while the text changes, and keep their column, as in Vim.
*/

using System.Runtime.CompilerServices;
using Termde.Core.Buffers;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* A place in a file: a line and a column, which it keeps when the line's text changes.
* </summary>
* <param name="buffer">The open file.</param>
* <param name="line">The line.</param>
* <param name="column">The column, in UTF-16 code units; past the line's end for its end.</param>
*/
internal sealed class VimPlace(EditorBuffer buffer, int line, int column)
{
    /** <summary>The open file, or one that was closed since.</summary> */
    public EditorBuffer Buffer { get; } = buffer;

    /** <summary>The line.</summary> */
    public int Line { get; set; } = line;

    /** <summary>The column.</summary> */
    public int Column { get; set; } = column;

    /** <summary>Whether it can still be gone to: the file is open, or can be opened again.</summary> */
    public bool IsReachable => !Buffer.IsClosed || Buffer.Path is not null;

    /**
    * <summary>
    * Makes a place of an offset.
    * </summary>
    * <param name="buffer">The open file.</param>
    * <param name="text">Its text.</param>
    * <param name="offset">The offset.</param>
    * <returns>The place.</returns>
    */
    public static VimPlace At(EditorBuffer buffer, ITextSnapshot text, int offset)
    {
        TextPosition position = text.GetPosition(offset);
        return new VimPlace(buffer, position.Line, position.Column);
    }

    /**
    * <summary>
    * Where the place is in a text, which may have become shorter than it was.
    * </summary>
    * <param name="text">The text.</param>
    * <returns>The offset.</returns>
    */
    public int OffsetIn(ITextSnapshot text)
    {
        int line = Math.Min(Line, text.LineCount - 1);
        return text.GetLineStart(line) + Math.Min(Column, text.GetLineLength(line));
    }

    /**
    * <summary>
    * Follows a change of the text.
    * </summary>
    * <param name="change">The change.</param>
    * <param name="before">The text before it.</param>
    * <returns>False when the line it was on is gone, and the place is where that line was.</returns>
    */
    public bool Follow(TextChange change, ITextSnapshot before)
    {
        (int first, int last) = (change.Start.Line, change.OldEnd.Line);
        int added = change.NewEnd.Line - first;
        if (Line < first)
        {
            return true;
        }

        // Whole lines go or come in from the first column on, or from the break before them
        bool fromStart = change is { Start.Column: 0, OldEnd.Column: 0 } && (change.InsertedText.Length == 0 || change.InsertedText.EndsWith('\n'));
        bool fromBreak = !fromStart && change.RemovedText.StartsWith('\n') && (change.InsertedText.Length == 0 || change.InsertedText.StartsWith('\n'))
            && change.OldEnd.Column == before.GetLineLength(last);
        if (fromStart || fromBreak)
        {
            int start = fromStart ? first : first + 1;
            int end = fromStart ? last : last + 1;
            if (Line >= end)
            {
                Line += change.LineDelta;
            }
            else if (Line >= start && Line - start >= end - start + change.LineDelta)
            {
                Line = Math.Max(0, start);
                return false;
            }

            return true;
        }

        if (Line == first)
        {
            return true;
        }

        if (Line == last)
        {
            // Text after the change moves with it, to the line it was joined to
            Column = change.NewEnd.Column + Math.Max(0, Column - change.OldEnd.Column);
            Line = change.NewEnd.Line;
        }
        else
        {
            Line = Line > last ? Line + change.LineDelta : first + Math.Min(Line - first, added);
        }

        return true;
    }
}

/**
* <summary>
* A Visual selection remembered, for gv and the marks at its ends.
* </summary>
* <param name="Anchor">Where it started.</param>
* <param name="Active">Where its cursor was.</param>
* <param name="Kind">What it selected.</param>
* <param name="DesiredCell">The cell its cursor aimed for; null for its own.</param>
*/
internal sealed record VimSelected(VimPlace Anchor, VimPlace Active, SelectionKind Kind, int? DesiredCell);

/**
* <summary>
* The marks of one open file.
* </summary>
* <param name="buffer">The file.</param>
*/
internal sealed class VimFileMarks(EditorBuffer buffer)
{
    /** <summary>The most marks of deleted lines kept for undo.</summary> */
    private const int MostLost = 100;

    /** <summary>The marks by name.</summary> */
    private readonly Dictionary<char, VimPlace> _marks = [];

    /** <summary>The marks whose lines were deleted, with the line's text, for undo to bring back.</summary> */
    private readonly List<(char Name, VimPlace Place, string Text)> _lost = [];

    /** <summary>Whether the next change starts what the marks for the last change are around.</summary> */
    private bool _startsChange = true;

    /** <summary>The Visual selection there is now; null for none.</summary> */
    public VimSelected? Selecting { get; set; }

    /** <summary>The last Visual selection that ended; null for none.</summary> */
    public VimSelected? Selected { get; set; }

    /** <summary>The marks set by name, but for those of the last change.</summary> */
    public IEnumerable<(char Name, VimPlace Place)> Named => _marks.Where(mark => mark.Key is not ('[' or ']' or '.')).Select(mark => (mark.Key, mark.Value));

    /** <summary>Whether an undo or a redo is changing the text, which brings back the marks of the lines it does.</summary> */
    public bool IsRestoring { get; set; }

    /**
    * <summary>
    * Sets a mark.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="place">Where.</param>
    */
    public void Set(char name, VimPlace place)
    {
        if (name is '<' or '>')
        {
            // The ends of the last selection, which stays as it is otherwise
            VimPlace other = Get(name == '<' ? '>' : '<') ?? place;
            Selected = new VimSelected(name == '<' ? place : other, name == '<' ? other : place, Selected?.Kind ?? SelectionKind.Character, null);
            return;
        }

        _marks[name] = place;
        _lost.RemoveAll(lost => lost.Name == name);
    }

    /**
    * <summary>
    * Finds a mark.
    * </summary>
    * <param name="name">Its name.</param>
    * <returns>Where it is; null when it is not set.</returns>
    */
    public VimPlace? Get(char name)
    {
        if (name is not ('<' or '>'))
        {
            return _marks.GetValueOrDefault(name);
        }

        if (Selected is not { } selected)
        {
            return null;
        }

        bool reversed = (selected.Active.Line, selected.Active.Column).CompareTo((selected.Anchor.Line, selected.Anchor.Column)) < 0;
        VimPlace end = reversed == (name == '<') ? selected.Active : selected.Anchor;
        return selected.Kind == SelectionKind.Line ? new VimPlace(end.Buffer, end.Line, name == '<' ? 0 : int.MaxValue) : end;
    }

    /**
    * <summary>
    * Starts a change: the marks at its start and end are for what changes from now on.
    * </summary>
    */
    public void StartChange()
    {
        _startsChange = true;
    }

    /**
    * <summary>
    * Ends a change other than typing: the mark at its end is on the last character, or the
    * last line, rather than after it.
    * </summary>
    */
    public void EndChange()
    {
        if (!_startsChange && _marks.TryGetValue('[', out VimPlace? start) && _marks.TryGetValue(']', out VimPlace? end)
            && (end.Line, end.Column).CompareTo((start.Line, start.Column)) > 0)
        {
            _marks[']'] = end.Column == 0
                ? new VimPlace(buffer, end.Line - 1, 0)
                : new VimPlace(buffer, end.Line, TextMotions.PreviousClusterBoundary(buffer.Text.Current, end.OffsetIn(buffer.Text.Current)) - buffer.Text.Current.GetLineStart(end.Line));
        }
    }

    /**
    * <summary>
    * Marks the text a command worked on.
    * </summary>
    * <param name="start">Its start.</param>
    * <param name="last">Its last character.</param>
    */
    public void SetChanged(VimPlace start, VimPlace last)
    {
        _marks['['] = start;
        _marks[']'] = last;
    }

    /**
    * <summary>
    * Follows changes of the text.
    * </summary>
    * <param name="changes">The changes.</param>
    */
    public void Follow(TextChangeSet changes)
    {
        foreach (TextChange change in changes.Changes)
        {
            foreach ((char name, VimPlace place) in _marks.ToArray())
            {
                (int line, int column) = (place.Line, place.Column);
                if (!place.Follow(change, changes.Before) && char.IsAsciiLetter(name))
                {
                    _marks.Remove(name);
                    _lost.Add((name, new VimPlace(buffer, line, column), changes.Before.GetLineText(Math.Min(line, changes.Before.LineCount - 1))));
                    _lost.RemoveRange(0, Math.Max(0, _lost.Count - MostLost));
                }
            }

            foreach (VimSelected selected in new[] { Selecting, Selected }.OfType<VimSelected>())
            {
                selected.Anchor.Follow(change, changes.Before);
                selected.Active.Follow(change, changes.Before);
            }
        }

        if (IsRestoring)
        {
            Restore(changes);
        }

        if (changes.Changes.Count > 0)
        {
            List<TextSpan> inserted = Inserted(changes);
            TextPosition start = changes.After.GetPosition(inserted[0].Offset);
            TextPosition end = changes.After.GetPosition(inserted[^1].End);
            VimPlace first = new(buffer, start.Line, start.Column);
            VimPlace last = new(buffer, end.Line, end.Column);
            if (!_startsChange && _marks.TryGetValue('[', out VimPlace? before) && _marks.TryGetValue(']', out VimPlace? after))
            {
                first = (before.Line, before.Column).CompareTo((first.Line, first.Column)) < 0 ? before : first;
                last = (after.Line, after.Column).CompareTo((last.Line, last.Column)) > 0 ? after : last;
            }

            // Undo marks the lines, and a change what is in them
            SetChanged(IsRestoring ? new VimPlace(buffer, first.Line, 0) : first, IsRestoring ? new VimPlace(buffer, last.Line, 0) : last);
            _marks['.'] = new VimPlace(buffer, start.Line, IsRestoring ? 0 : start.Column);
            _startsChange = false;
        }
    }

    /**
    * <summary>
    * Where the text the changes put in is after all of them, from the start of the text on.
    * </summary>
    * <param name="changes">The changes.</param>
    * <returns>The text put in by each; empty for one that only deleted.</returns>
    */
    private static List<TextSpan> Inserted(TextChangeSet changes)
    {
        List<TextSpan> inserted = [];
        int moved = 0;
        foreach (TextChange change in changes.Changes.Reverse())
        {
            inserted.Add(new TextSpan(change.Offset + moved, change.InsertedText.Length));
            moved += change.InsertedText.Length - change.RemovedText.Length;
        }

        return inserted;
    }

    /**
    * <summary>
    * Brings back the marks of lines an undo brought back.
    * </summary>
    * <param name="changes">What the undo changed.</param>
    */
    private void Restore(TextChangeSet changes)
    {
        foreach (TextSpan inserted in Inserted(changes))
        {
            int first = changes.After.GetPosition(inserted.Offset).Line;
            int last = changes.After.GetPosition(inserted.End).Line;
            for (int index = _lost.Count - 1; index >= 0; index--)
            {
                (char name, VimPlace place, string text) = _lost[index];
                if (place.Line >= first && place.Line <= last && changes.After.GetLineText(place.Line) == text)
                {
                    _lost.RemoveAt(index);
                    _marks.TryAdd(name, place);
                }
            }
        }
    }
}

/**
* <summary>
* The marks of every file, and the jumps. Belongs to the editor's loop.
* </summary>
*/
internal sealed class VimMarks
{
    /** <summary>The most jumps kept.</summary> */
    public const int MostJumps = 100;

    /** <summary>The marks of each open file.</summary> */
    private readonly ConditionalWeakTable<EditorBuffer, VimFileMarks> _files = [];

    /** <summary>The marks with capital letters, which are in any file.</summary> */
    private readonly Dictionary<char, VimPlace> _anywhere = [];

    /** <summary>Where jumps started, the oldest first.</summary> */
    private readonly List<VimPlace> _jumps = [];

    /** <summary>The jump Ctrl-O and Ctrl-I are at; the number of jumps when they are at none.</summary> */
    private int _jump;

    /** <summary>Where the last jump started, which two quotes go back to; null before the first.</summary> */
    private VimPlace? _lastJump;

    /** <summary>Where the jump before the last started, for when the last went nowhere.</summary> */
    private VimPlace? _jumpBefore;

    /** <summary>Whether the command being run jumps.</summary> */
    private bool _hasJumped;

    /**
    * <summary>
    * The marks of an open file, which follow its text from now on.
    * </summary>
    * <param name="buffer">The file.</param>
    * <returns>Its marks.</returns>
    */
    public VimFileMarks Of(EditorBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (_files.TryGetValue(buffer, out VimFileMarks? marks))
        {
            return marks;
        }

        marks = new VimFileMarks(buffer);
        _files.Add(buffer, marks);
        buffer.Text.Changed += (_, changes) =>
        {
            marks.Follow(changes);
            foreach (VimPlace place in _jumps.Concat(_anywhere.Values).Append(_lastJump).Append(_jumpBefore).OfType<VimPlace>().Where(place => place.Buffer == buffer).Distinct().ToArray())
            {
                foreach (TextChange change in changes.Changes)
                {
                    // The start of the last jump goes with its line; jumps go on from where it was
                    if (!place.Follow(change, changes.Before))
                    {
                        _lastJump = place == _lastJump ? new VimPlace(buffer, -1, 0) : _lastJump;
                        _jumpBefore = place == _jumpBefore ? new VimPlace(buffer, -1, 0) : _jumpBefore;
                    }
                }
            }
        };
        return marks;
    }

    /**
    * <summary>
    * Starts with a file that is shown: until a jump in it, two quotes go to its start.
    * </summary>
    * <param name="buffer">The file.</param>
    */
    public void Show(EditorBuffer buffer)
    {
        Of(buffer);
        if (_lastJump?.Buffer != buffer)
        {
            _lastJump = new VimPlace(buffer, 0, 0);
        }
    }

    /**
    * <summary>
    * Sets a mark.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="place">Where.</param>
    * <returns>False when there is no mark of that name to set.</returns>
    */
    public bool Set(char name, VimPlace place)
    {
        ArgumentNullException.ThrowIfNull(place);
        VimFileMarks marks = Of(place.Buffer);
        if (name is '\'' or '`')
        {
            AddJump(place);
            _hasJumped = false;
        }
        else if (char.IsAsciiLetterUpper(name))
        {
            _anywhere[name] = place;
        }
        else if (char.IsAsciiLetterLower(name) || name is '[' or ']' or '<' or '>' or '"')
        {
            marks.Set(name, place);
        }
        else
        {
            return false;
        }

        return true;
    }

    /**
    * <summary>
    * Finds a mark.
    * </summary>
    * <param name="name">Its name.</param>
    * <param name="buffer">The file it is asked for in.</param>
    * <returns>Where it is, for a capital letter perhaps in another file; null when it is not set.</returns>
    */
    public VimPlace? Get(char name, EditorBuffer buffer)
    {
        return name is '\'' or '`' ? (_lastJump is { Line: >= 0 } last && last.Buffer == buffer ? last : null)
            : char.IsAsciiLetterUpper(name) ? _anywhere.GetValueOrDefault(name) is { IsReachable: true } place ? place : null
            : Of(buffer).Get(name);
    }

    /**
    * <summary>
    * Remembers where a jump starts.
    * </summary>
    * <param name="from">The place.</param>
    */
    public void AddJump(VimPlace from)
    {
        ArgumentNullException.ThrowIfNull(from);
        Of(from.Buffer);
        _jumpBefore = _lastJump;
        _hasJumped = true;
        _lastJump = from;
        _jumps.Add(from);
        _jumps.RemoveRange(0, Math.Max(0, _jumps.Count - MostJumps));
        _jump = _jumps.Count;
    }

    /**
    * <summary>
    * Moves whole lines with every mark in them, which otherwise would be gone with the lines.
    * </summary>
    * <param name="buffer">The file.</param>
    * <param name="first">The first line.</param>
    * <param name="last">The last line.</param>
    * <param name="by">How many lines on they go; negative for back.</param>
    * <param name="move">Moves the text.</param>
    */
    public void MoveLines(EditorBuffer buffer, int first, int last, int by, Action move)
    {
        ArgumentNullException.ThrowIfNull(move);
        VimFileMarks marks = Of(buffer);
        (char Name, VimPlace Place)[] named = [.. marks.Named.Where(mark => mark.Place.Line >= first && mark.Place.Line <= last).Select(mark => (mark.Name, new VimPlace(buffer, mark.Place.Line + by, mark.Place.Column)))];
        (VimPlace Place, int Line, int Column)[] others = [.. _jumps.Concat(_anywhere.Values).Append(_lastJump).Append(_jumpBefore).OfType<VimPlace>()
            .Where(place => place.Buffer == buffer && place.Line >= first && place.Line <= last)
            .Distinct()
            .Select(place => (place, place.Line + by, place.Column))];
        (VimPlace? lastJump, VimPlace? jumpBefore) = (_lastJump, _jumpBefore);
        move();
        foreach ((char name, VimPlace place) in named)
        {
            marks.Set(name, place);
        }

        foreach ((VimPlace place, int line, int column) in others)
        {
            (place.Line, place.Column) = (line, column);
            _lastJump = place == lastJump ? place : _lastJump;
            _jumpBefore = place == jumpBefore ? place : _jumpBefore;
        }
    }

    /**
    * <summary>
    * Ends a command: a jump that went nowhere is not what two quotes go back to.
    * </summary>
    * <param name="cursor">Where it ended.</param>
    */
    public void EndJump(VimPlace cursor)
    {
        ArgumentNullException.ThrowIfNull(cursor);
        if (_hasJumped && _lastJump is { } last && last.Buffer == cursor.Buffer && _jumpBefore is not { Line: < 0 } && (last.Line < 0 || (last.Line, last.Column) == (cursor.Line, cursor.Column)))
        {
            _lastJump = _jumpBefore;
        }

        _hasJumped = false;
    }

    /**
    * <summary>
    * Goes through the jumps. The first step back remembers where it starts, so the way
    * forward leads there again.
    * </summary>
    * <param name="cursor">Where the cursor is.</param>
    * <param name="steps">How many jumps to go on; negative to go back.</param>
    * <returns>Where to go; null when there are not that many.</returns>
    */
    public VimPlace? Step(VimPlace cursor, int steps)
    {
        ArgumentNullException.ThrowIfNull(cursor);
        Tidy();
        if (_jump + (long)steps < 0 || _jump + (long)steps >= _jumps.Count)
        {
            return null;
        }

        if (_jump == _jumps.Count)
        {
            AddJump(cursor);
            _jump--;
            if (_jump + steps < 0)
            {
                return null;
            }
        }

        _jump += steps;
        return _jumps[_jump];
    }

    /**
    * <summary>
    * Leaves only the last jump from each line, and none from files that are gone.
    * </summary>
    */
    private void Tidy()
    {
        bool isAtEnd = _jump == _jumps.Count;
        for (int index = _jumps.Count - 1; index >= 0; index--)
        {
            VimPlace jump = _jumps[index];
            if (!jump.IsReachable || _jumps.FindIndex(index + 1, later => later.Buffer == jump.Buffer && later.Line == jump.Line) >= 0)
            {
                _jumps.RemoveAt(index);
                _jump -= index < _jump ? 1 : 0;
            }
        }

        _jump = isAtEnd ? _jumps.Count : Math.Min(_jump, _jumps.Count);
    }
}

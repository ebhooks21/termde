/**
* VimEngine.TextCommands.cs
* Author: Eric Hooks, 2026
* Purpose: The commands of the command line that work on lines of the text: :d, :y, :m, :t,
* the two that indent, :g, :undo, :redo, and :noh.
*/
using System.Text.RegularExpressions;
using Termde.Core.Buffers;
using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Text;

namespace Termde.Core.Vim;

/**
* <summary>
* The part of the <see cref="VimEngine"/> that runs the commands for lines.
* </summary>
*/
public sealed partial class VimEngine
{
    /** <summary>Whether :g is running its command, which makes no jumps and says nothing about what is not found.</summary> */
    private bool _isGlobal;

    /** <summary>Follows the lines :g goes to; null while it is not running.</summary> */
    private VimLineFollower? _follower;

    /**
    * <summary>
    * The commands that work on the text.
    * </summary>
    * <returns>The commands.</returns>
    */
    private IEnumerable<ExCommand> GetTextCommands()
    {
        ExCommand lines = new() { Name = string.Empty, Shortest = 1, Range = ExRangeKind.Lines, TakesCount = true, Argument = ExArgument.None, Run = _ => Task.FromResult<ExMessage?>(null) };
        yield return lines with { Name = "delete", TakesRegister = true, Run = call => InEditor(editor => Operate(editor, VimOperators.Delete, call)) };
        yield return lines with { Name = "yank", TakesRegister = true, Run = call => InEditor(editor => Yank(editor, call)) };
        yield return lines with { Name = ">", Run = call => InEditor(editor => Operate(editor, VimOperators.Indent, call)) };
        yield return lines with { Name = "<", Run = call => InEditor(editor => Operate(editor, VimOperators.Outdent, call)) };
        yield return lines with { Name = "move", TakesCount = false, Argument = ExArgument.Line, Run = call => InEditor(editor => MoveLines(editor, call)) };
        yield return lines with { Name = "copy", Shortest = 2, TakesCount = false, Argument = ExArgument.Line, Run = call => InEditor(editor => CopyLines(editor, call)) };
        yield return lines with { Name = "t", TakesCount = false, Argument = ExArgument.Line, Run = call => InEditor(editor => CopyLines(editor, call)) };

        ExCommand substitute = lines with { Name = "substitute", TakesCount = false, Argument = ExArgument.Optional, FindEnd = ExSubstitute.FindEnd, Run = call => SubstituteAsync(call, repeatsSearch: false) };
        yield return substitute;
        yield return substitute with { Name = "&" };
        yield return substitute with { Name = "~", Run = call => SubstituteAsync(call, repeatsSearch: true) };

        // Its command is all that follows, each | included
        ExCommand global = substitute with { Name = "global", Range = ExRangeKind.File, TakesBang = true, FindEnd = (text, _) => text.Length, Run = call => RunGlobalAsync(call, call.HasBang) };
        yield return global;
        yield return global with { Name = "vglobal", TakesBang = false, Run = call => RunGlobalAsync(call, inverted: true) };

        yield return new ExCommand { Name = "undo", Shortest = 1, Argument = ExArgument.None, Run = _ => InEditor(_ => null, () => Undo(redo: false)) };
        yield return new ExCommand { Name = "redo", Shortest = 3, Argument = ExArgument.None, Run = _ => InEditor(_ => null, () => Undo(redo: true)) };
        yield return new ExCommand
        {
            Name = "nohlsearch",
            Shortest = 3,
            Argument = ExArgument.None,
            Run = _ =>
            {
                StopMarking();
                _workbench.RefreshEditorInput();
                return Task.FromResult<ExMessage?>(null);
            },
        };
    }

    /**
    * <summary>
    * Runs a command in the editor.
    * </summary>
    * <param name="run">What it does; it says what to say, or null.</param>
    * <param name="then">What it does after that as a command of its own; null for nothing.</param>
    * <returns>A task that is done, with what to say.</returns>
    */
    private Task<ExMessage?> InEditor(Func<Editor, ExMessage?> run, Action? then = null)
    {
        ExMessage? said = ExMessage.Error(NoFileOpen);
        Act(editor => said = run(editor));
        then?.Invoke();
        return Task.FromResult<ExMessage?>(said);
    }

    /**
    * <summary>
    * Marks no matches any more, until the next search.
    * </summary>
    */
    private void StopMarking()
    {
        _marksLast = false;
        _highlight = null;
    }

    /**
    * <summary>
    * Remembers where the cursor is as the start of a jump. All that :g does is one jump.
    * </summary>
    * <param name="editor">The editor.</param>
    */
    private void AddJump(Editor editor)
    {
        if (!_isGlobal)
        {
            _marks.AddJump(PlaceOf(editor));
        }
    }

    /**
    * <summary>
    * The first character of a line that is not blank.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line, from 0.</param>
    * <returns>A cursor there.</returns>
    */
    private static SelectionSet AtLine(ITextSnapshot text, int line)
    {
        return SelectionSet.Caret(TextMotions.FirstNonBlank(text, text.GetLineStart(Math.Clamp(line, 0, text.LineCount - 1))));
    }

    /**
    * <summary>
    * Runs an operator that changes lines. Unlike the keys, it is nothing for . to repeat.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="chosen">The operator.</param>
    * <param name="call">The lines, the register, and how often.</param>
    * <returns>What to say.</returns>
    */
    private ExMessage? Operate(Editor editor, VimOperator chosen, ExCall call)
    {
        ITextSnapshot text = editor.Text;
        int first = TextMotions.FirstNonBlank(text, text.GetLineStart(call.Range.First - 1));
        VimRange range = VimRange.Lines(text, first, call.Range.Last - 1);
        _register = call.Register;
        AddJump(editor);
        ChangeLines(editor, () => Run(editor, chosen, range, call.Times));
        if (chosen != VimOperators.Delete)
        {
            editor.SetSelections(AtLine(editor.Text, range.LastLine));
        }

        return null;
    }

    /**
    * <summary>
    * Changes lines as one step for undo, with the marks around them.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="change">The change.</param>
    */
    private void ChangeLines(Editor editor, Action change)
    {
        VimFileMarks marks = _marks.Of(editor.Buffer);
        marks.StartChange();
        BeginStep(editor);
        change();
        EndStep(editor);
        marks.EndChange();
    }

    /**
    * <summary>
    * Copies lines, the cursor where it is.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="call">The lines and the register.</param>
    * <returns>What to say.</returns>
    */
    private ExMessage? Yank(Editor editor, ExCall call)
    {
        ITextSnapshot text = editor.Text;
        _register = call.Register;
        VimRange range = VimRange.Lines(text, text.GetLineStart(call.Range.First - 1), call.Range.Last - 1);
        Keep(VimText.Of(text, range), deleted: false);
        MarkLines(editor, range.FirstLine, range.LastLine);
        return null;
    }

    /**
    * <summary>
    * Puts the marks for the last change around lines.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="first">The first line, from 0.</param>
    * <param name="last">The last line.</param>
    */
    private void MarkLines(Editor editor, int first, int last)
    {
        _marks.Of(editor.Buffer).SetChanged(new VimPlace(editor.Buffer, first, 0), new VimPlace(editor.Buffer, last, int.MaxValue));
    }

    /**
    * <summary>
    * Moves lines after another, with their marks, the cursor on the last of them.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="call">The lines, and the one to put them after.</param>
    * <returns>What to say.</returns>
    */
    private ExMessage? MoveLines(Editor editor, ExCall call)
    {
        (int first, int last, int after) = (call.Range.First - 1, call.Range.Last - 1, call.Line);
        if (after > first && after <= last)
        {
            return ExMessage.Error("Cannot move a range of lines into itself");
        }

        if (after == first || after == last + 1)
        {
            // They are there already
            editor.SetSelections(AtLine(editor.Text, last));
            return null;
        }

        ITextSnapshot text = editor.Text;
        int start = text.GetLineStart(first);
        int end = text.GetLineStart(last) + text.GetLineLength(last);
        TextEdit removed = last < text.LineCount - 1 ? TextEdit.Delete(start, end + 1 - start) : TextEdit.Delete(start - 1, end - (start - 1));
        TextEdit added = Added(text, after, text.GetText(start, end - start));
        int target = after > last ? after - (last - first + 1) : after;
        ChangeLines(editor, () => _marks.MoveLines(editor.Buffer, first, last, target - first, () =>
            editor.Edit(after > last ? [removed, added] : [added, removed], changes => AtLine(changes.After, target + last - first))));
        MarkLines(editor, target, target + last - first);
        return null;
    }

    /**
    * <summary>
    * Copies lines after another, the cursor on the last copy.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="call">The lines, and the one to put the copies after.</param>
    * <returns>What to say.</returns>
    */
    private ExMessage? CopyLines(Editor editor, ExCall call)
    {
        ITextSnapshot text = editor.Text;
        int last = call.Range.Last - 1;
        int start = text.GetLineStart(call.Range.First - 1);
        TextEdit added = Added(text, call.Line, text.GetText(start, text.GetLineStart(last) + text.GetLineLength(last) - start));
        int lastCopy = call.Line + last - (call.Range.First - 1);
        ChangeLines(editor, () => editor.Edit([added], changes => AtLine(changes.After, lastCopy)));
        MarkLines(editor, call.Line, lastCopy);
        return null;
    }

    /**
    * <summary>
    * The edit that puts lines after another.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="after">The line, from 1; 0 for before the first.</param>
    * <param name="lines">The lines, without the last one's break.</param>
    * <returns>The edit.</returns>
    */
    private static TextEdit Added(ITextSnapshot text, int after, string lines)
    {
        return after < text.LineCount ? TextEdit.Insert(text.GetLineStart(after), lines + "\n") : TextEdit.Insert(text.Length, "\n" + lines);
    }

    /**
    * <summary>
    * Runs a command on each line that has a match, or that has none. The lines are found
    * first, and followed while the command changes the text. An error does not end it, as in Vim.
    * </summary>
    * <param name="call">The lines, the pattern, and the command.</param>
    * <param name="inverted">Whether it is for the lines without a match (:v).</param>
    * <returns>What to say.</returns>
    */
    private async Task<ExMessage?> RunGlobalAsync(ExCall call, bool inverted)
    {
        if (_isGlobal)
        {
            return ExMessage.Error("Cannot do :global recursive");
        }

        (string typed, string command, string? error) = ExSubstitute.ReadGlobal(call.Argument);
        if (error is not null)
        {
            return ExMessage.Error(error);
        }

        if (_editor is not { } editor || TakePattern(typed) is not { } search)
        {
            return ExMessage.Error(NoPattern);
        }

        VimPattern pattern = PatternOf(search);
        Mark(pattern);
        if (pattern.Error is not null)
        {
            return ExMessage.Error(pattern.Error);
        }

        List<VimPlace> lines;
        try
        {
            lines = FindLines(editor, pattern, call.Range, inverted);
        }
        catch (RegexMatchTimeoutException)
        {
            return ExMessage.Error(TookTooLong(pattern));
        }

        if (lines.Count == 0)
        {
            return new ExMessage(inverted ? $"Pattern found in every line: {pattern.Text}" : $"Pattern not found: {pattern.Text}");
        }

        return await RunOnLinesAsync(editor.Buffer, lines, command);
    }

    /**
    * <summary>
    * Finds the lines :g is for.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="pattern">The pattern.</param>
    * <param name="range">The lines to look in.</param>
    * <param name="inverted">Whether to find those without a match.</param>
    * <returns>The starts of the lines.</returns>
    * <exception cref="RegexMatchTimeoutException">It took too long.</exception>
    */
    private List<VimPlace> FindLines(Editor editor, VimPattern pattern, ExRange range, bool inverted)
    {
        ITextSnapshot text = editor.Text;
        VimSubstitution matches = new(pattern, new VimReplacement(string.Empty), text, range.First - 1, range.Last - 1, all: false, SearchedText);
        HashSet<int> matching = [];
        while (matches.MoveNext())
        {
            // A match with \zs may start on a line after the one it was found in
            matching.Add(text.GetPosition(Math.Min(matches.FoundAt, text.Length)).Line);
            matches.LeaveLine();
        }

        return [.. Enumerable.Range(range.First - 1, range.Last - range.First + 1).Where(line => matching.Contains(line) != inverted).Select(line => new VimPlace(editor.Buffer, line, 0))];
    }

    /**
    * <summary>
    * Runs a command on lines, one after another, while their file is shown; without a
    * command it only goes to the last one.
    * </summary>
    * <param name="buffer">The file.</param>
    * <param name="lines">The starts of the lines.</param>
    * <param name="command">The command, or several with | between them.</param>
    * <returns>What to say.</returns>
    */
    private async Task<ExMessage?> RunOnLinesAsync(EditorBuffer buffer, List<VimPlace> lines, string command)
    {
        bool isEmpty = command.Trim().Length == 0;
        int next = isEmpty ? lines.Count - 1 : 0;
        (int Taken, int Lines) before = _substituted;
        ExMessage? failed = null;
        VimLineFollower follower = new(lines);
        _follower = follower;
        void Follow(object? sender, TextChangeSet changes)
        {
            follower.Follow(changes, next);
        }

        buffer.Text.Changed += Follow;
        _isGlobal = true;
        _stopsGlobal = false;
        _workbench.HoldsEditorView = true;
        try
        {
            // It ends with all of them, and is none if that is where it started
            Act(editor => _marks.AddJump(PlaceOf(editor)));
            while (next < lines.Count && !_stopsGlobal && _editor?.Buffer == buffer)
            {
                if (follower.Take(next++) is not { } line)
                {
                    continue;
                }

                Act(editor => editor.SetSelections(SelectionSet.Caret(editor.Text.GetLineStart(Math.Min(line, editor.Text.LineCount - 1)))));
                failed = isEmpty ? null : await RunEachAsync(_commands.Read(command)) ?? failed;
            }
        }
        finally
        {
            _isGlobal = false;
            _follower = null;
            buffer.Text.Changed -= Follow;
            _workbench.HoldsEditorView = false;
        }

        bool hasReplaced = _substituted.Taken > before.Taken;
        Act(editor =>
        {
            if (hasReplaced)
            {
                editor.SetSelections(AtLine(editor.Text, editor.Text.GetPosition(editor.Selections.Primary.Active).Line));
            }
        });
        if (isEmpty)
        {
            return new ExMessage(lines.Count == 1 ? "1 matching line" : $"{lines.Count} matching lines");
        }

        return failed ?? (hasReplaced ? Report((_substituted.Taken - before.Taken, _substituted.Lines - before.Lines), isCounted: false) : null);
    }
}

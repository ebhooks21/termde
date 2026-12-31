/**
* VimEngine.Substitute.cs
* Author: Eric Hooks, 2026
* Purpose: The part of the Vim engine that replaces text: :s with its flags, its repeats, and
* the question it asks for each match with the flag c.
*/
using System.Text.RegularExpressions;
using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Vim;

/**
* <summary>
* The part of the <see cref="VimEngine"/> that replaces text.
* </summary>
*/
public sealed partial class VimEngine
{
    /** <summary>What is said without a pattern to use again.</summary> */
    private const string NoPattern = "No previous search pattern";

    /** <summary>The most replacements that are not worth a message.</summary> */
    private const int FewReplacements = 2;

    /** <summary>What can be answered when :s asks: yes, no, all, last, and quit.</summary> */
    private const string Answers = "ynalq";

    /** <summary>The search whose matches were last replaced; null before the first.</summary> */
    private VimSearch? _substituteSearch;

    /** <summary>What they were last replaced by, as typed; null before the first.</summary> */
    private string? _replacementTyped;

    /** <summary>The same, with what each ~ in it stood for, which one in the next stands for.</summary> */
    private string? _replacementMeant;

    /** <summary>The flags of the last replacing.</summary> */
    private ExSubstituteFlags _substituteFlags;

    /** <summary>How many matches were replaced so far, and in how many lines, for :g to say how many it did.</summary> */
    private (int Taken, int Lines) _substituted;

    /** <summary>What waits for the answer to a question; null when none is asked.</summary> */
    private TaskCompletionSource<char?>? _question;

    /** <summary>Completes when a question is asked, so the keys that answer it do not wait.</summary> */
    private TaskCompletionSource? _asks;

    /** <summary>The line being run, which the keys typed after it wait for.</summary> */
    private Task _run = Task.CompletedTask;

    /** <summary>Whether :g goes to no other line.</summary> */
    private bool _stopsGlobal;

    /**
    * <summary>
    * Replaces again what was last replaced: on the cursor's line, or as many as the count,
    * without the flags (&amp;), or in the whole text, with them, what was last searched for (g&amp;).
    * </summary>
    * <param name="everywhere">Whether in the whole text.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    public Task SubstituteAgainAsync(bool everywhere)
    {
        string? command = null;
        Command((_, count) =>
        {
            if (_input.Operator is null)
            {
                command = everywhere ? "%~&" : count > 1 ? $".,.+{count - 1}s" : "s";
            }
            else
            {
                Fail();
            }
        });
        return command is null ? Task.CompletedTask : RunHeldAsync(command);
    }

    /**
    * <summary>
    * Runs what was typed while the keys typed after it wait, except for those that answer
    * its questions.
    * </summary>
    * <param name="text">What was typed.</param>
    * <returns>A task that completes when it is done.</returns>
    */
    private Task RunHeldAsync(string text)
    {
        _run = RunAsync(text);
        HoldWhileRunning();
        return _run;
    }

    /**
    * <summary>
    * Makes the keys wait until the line being run is done, or asks something.
    * </summary>
    */
    private void HoldWhileRunning()
    {
        if (!_run.IsCompleted && _question is null)
        {
            _asks = new TaskCompletionSource();
            _player.HoldUntil(Task.WhenAny(_run, _asks.Task));
        }
    }

    /**
    * <summary>
    * Makes a pattern typed for a command the last one searched for, and the last one replaced.
    * </summary>
    * <param name="typed">The pattern; empty for the last one searched for.</param>
    * <returns>The search; null when none was searched for before.</returns>
    */
    private VimSearch? TakePattern(string typed)
    {
        VimSearch? last = _search;
        if (typed.Length > 0)
        {
            _searches.Add(typed);

            // n goes the way of the last search, and to the same place in the match
            _search = new VimSearch(typed, last is { Backward: true }, last?.Offset);
        }

        return _substituteSearch = _search;
    }

    /**
    * <summary>
    * What is said of a pattern that took too long.
    * </summary>
    * <param name="pattern">The pattern.</param>
    * <returns>The text.</returns>
    */
    private static string TookTooLong(VimPattern pattern)
    {
        return $"The search took too long: {pattern.Text}";
    }

    /**
    * <summary>
    * Replaces text in lines.
    * </summary>
    * <param name="call">The lines, the pattern, its replacement, and the flags.</param>
    * <param name="repeatsSearch">Whether the pattern is the last one searched for (:~), when none is typed.</param>
    * <returns>What to say.</returns>
    */
    private async Task<ExMessage?> SubstituteAsync(ExCall call, bool repeatsSearch)
    {
        ExSubstitute typed = ExSubstitute.Read(call.Argument, _substituteFlags);
        if (typed.Error is not null)
        {
            return ExMessage.Error(typed.Error);
        }

        if (typed.Pattern is null && _replacementTyped is null)
        {
            return ExMessage.Error("No previous substitute regular expression");
        }

        VimSearch? search = typed.Pattern is { } text ? TakePattern(text)
            : repeatsSearch || typed.UsesSearch ? _substituteSearch = _search
            : _substituteSearch;
        if (search is null || _editor is not { } editor)
        {
            return ExMessage.Error(NoPattern);
        }

        _substituteFlags = typed.Flags;
        _replacementTyped = typed.Pattern is null ? _replacementTyped! : typed.Replacement;
        _replacementMeant = VimReplacement.Complete(_replacementTyped, _replacementMeant);
        VimReplacement replacement = new(_replacementMeant);
        VimPattern pattern = typed.Flags.IgnoresCase is { } ignoresCase ? new VimPattern(search.Pattern, ignoresCase) : PatternOf(search);
        if ((pattern.Error ?? replacement.Error) is { } error)
        {
            return ExMessage.Error(error);
        }

        _marksLast = true;
        MarkLast();
        ExRange range = call.Range;
        if (typed.Count is { } count)
        {
            range = range with { First = range.Last, Last = (int)Math.Min(range.LineCount, range.Last + (long)count - 1) };
        }

        try
        {
            VimSubstitution matches = new(pattern, replacement, editor.Text, range.First - 1, range.Last - 1, typed.Flags.All, SearchedText);
            bool isJoin = pattern.Text == @"\n" && _replacementMeant.Length == 0 && typed.Flags is { Asks: false, Counts: false, IgnoresCase: null, MayFindNone: false };
            ExMessage? said = typed.Flags.Asks ? await AskForEachAsync(editor, matches, pattern)
                : typed.Flags.Counts ? Count(matches)
                : ReplaceAll(matches, isJoin);
            _substituted = (_substituted.Taken + matches.Taken, _substituted.Lines + matches.Lines);
            return said ?? (matches.HasFound ? (_isGlobal ? null : Report((matches.Taken, matches.Lines), isCounted: false))
                : _isGlobal || typed.Flags.MayFindNone ? null
                : ExMessage.Error($"Pattern not found: {pattern.Text}"));
        }
        catch (RegexMatchTimeoutException)
        {
            return ExMessage.Error(TookTooLong(pattern));
        }
    }

    /**
    * <summary>
    * Says how many matches were replaced, when they are more than a few.
    * </summary>
    * <param name="done">The matches, and the lines they were in.</param>
    * <param name="isCounted">Whether they were only counted, which is always said.</param>
    * <returns>What to say; null for nothing.</returns>
    */
    private static ExMessage? Report((int Taken, int Lines) done, bool isCounted)
    {
        string what = isCounted ? "match" : "substitution";
        string many = isCounted ? "matches" : "substitutions";
        return !isCounted && done.Taken <= FewReplacements ? null
            : new ExMessage($"{done.Taken} {(done.Taken == 1 ? what : many)} on {done.Lines} {(done.Lines == 1 ? "line" : "lines")}");
    }

    /**
    * <summary>
    * Counts matches, which leaves the text and the cursor.
    * </summary>
    * <param name="matches">The matches.</param>
    * <returns>How many there are; null for none.</returns>
    */
    private ExMessage? Count(VimSubstitution matches)
    {
        while (matches.MoveNext())
        {
            matches.CountOnly();
        }

        if (!matches.HasFound)
        {
            return null;
        }

        Act(editor =>
        {
            AddJump(editor);

            // As in Vim, only the line is as it was
            editor.SetSelections(AtLine(editor.Text, editor.Text.GetPosition(editor.Selections.Primary.Active).Line));
        });
        return Report((matches.Taken, matches.Lines), isCounted: true);
    }

    /**
    * <summary>
    * Replaces the matches left, all at once, the cursor on the first character of the last
    * line changed that is not blank.
    * </summary>
    * <param name="matches">The matches.</param>
    * <param name="isJoin">Whether it only joins lines, which leaves the cursor where the last two were joined, as J does.</param>
    * <returns>Null: what was done is said by what asked for it.</returns>
    */
    private ExMessage? ReplaceAll(VimSubstitution matches, bool isJoin)
    {
        List<TextEdit> edits = [];
        while (matches.MoveNext())
        {
            edits.Add(new TextEdit(matches.Span.Offset, matches.Span.Length, matches.Replacement));
            matches.Take();
        }

        if (edits.Count > 0)
        {
            Act(editor =>
            {
                AddJump(editor);
                ChangeLines(editor, () => Replace(editor, edits, isJoin));
            });
        }

        return null;
    }

    /**
    * <summary>
    * Makes the edits of a substitution.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="edits">The edits, in order; at least one.</param>
    * <param name="isJoin">Whether the cursor stays at the last one.</param>
    */
    private void Replace(Editor editor, List<TextEdit> edits, bool isJoin)
    {
        // The break after the last line is none, and joins nothing
        if (isJoin && edits.Count > 1 && edits[^1].Length == 0)
        {
            edits.RemoveAt(edits.Count - 1);
        }

        VimLineFollower? follower = _follower;
        int end = edits.Sum(edit => edit.Text.Length - edit.Length) + edits[^1].Offset + edits[^1].Length;
        follower?.IsReplacing = true;
        editor.Edit(
            [.. edits.Where(edit => edit.Length > 0 || edit.Text.Length > 0)],
            changes => isJoin && edits[^1].Length > 0 ? SelectionSet.Caret(end) : AtLine(changes.After, changes.After.GetPosition(end).Line));
        follower?.IsReplacing = false;
    }

    /**
    * <summary>
    * Asks for each match whether to replace it.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="matches">The matches.</param>
    * <param name="pattern">The pattern, whose matches are marked.</param>
    * <returns>Why it ended before the user ended it; null when it did not.</returns>
    */
    private async Task<ExMessage?> AskForEachAsync(Editor editor, VimSubstitution matches, VimPattern pattern)
    {
        // How far what was replaced moved the text after it
        int moved = 0;
        while (matches.MoveNext())
        {
            TextSpan match = new(matches.Span.Offset + moved, matches.Span.Length);
            bool isFirst = matches.Asked++ == 0;
            Act(shown =>
            {
                if (isFirst)
                {
                    AddJump(shown);
                    _marks.Of(shown.Buffer).StartChange();
                }

                shown.SetSelections(SelectionSet.Caret(match.Offset));
                _highlight = new VimHighlight(pattern, match);
                Say($"replace with {matches.Replacement.ReplaceLineEndings("\\r")} (y/n/a/q/l)?", StyleTokens.Default);
            });
            ITextSnapshot asked = editor.Text;
            _workbench.HoldsEditorView = false;
            char? answer = await AskAsync();
            _workbench.HoldsEditorView = _isGlobal;
            if (answer is null || !ReferenceEquals(asked, editor.Text))
            {
                // Another file is shown, or the text changed meanwhile, as when it is read again from disk, and the matches are elsewhere
                return ExMessage.Error("Interrupted");
            }

            _message = null;
            if (answer == 'n')
            {
                matches.Leave();
                continue;
            }

            if (answer == 'q')
            {
                break;
            }

            // Those made together are all where the ones before moved them to
            List<TextEdit> edits = [new TextEdit(match.Offset, match.Length, matches.Replacement)];
            matches.Take();
            while (answer == 'a' && matches.MoveNext())
            {
                edits.Add(new TextEdit(matches.Span.Offset + moved, matches.Span.Length, matches.Replacement));
                matches.Take();
            }

            moved += edits[0].Text.Length - match.Length;
            Act(shown =>
            {
                Replace(shown, edits, isJoin: false);
                if (answer != 'a')
                {
                    shown.SetSelections(SelectionSet.Caret(TextMotions.LineStart(shown.Text, shown.Selections.Primary.Active)));
                }
            });
            if (answer != 'y')
            {
                break;
            }
        }

        MarkLast();
        _marks.Of(editor.Buffer).EndChange();
        _workbench.RefreshEditorInput();
        return null;
    }

    /**
    * <summary>
    * Waits for the key that answers what the command line asks.
    * </summary>
    * <returns>The answer; null when none can be given any more, as when another file is shown.</returns>
    */
    private Task<char?> AskAsync()
    {
        TaskCompletionSource<char?> question = new();
        bool asked = false;
        Act(_ =>
        {
            _input.Await(new VimAwaited(string.Empty, Answer));
            _question = question;
            asked = true;
        });
        if (!asked)
        {
            return Task.FromResult<char?>(null);
        }

        _asks?.TrySetResult();
        return question.Task;
    }

    /**
    * <summary>
    * Answers what the command line asks; it goes on asking after a key that is no answer.
    * </summary>
    * <param name="typed">The key's text.</param>
    */
    private void Answer(string typed)
    {
        if (_question is not { } question || typed is not [char answer] || !Answers.Contains(answer, StringComparison.Ordinal))
        {
            return;
        }

        _question = null;
        Act(_ => _input.Clear());
        question.SetResult(answer);
        HoldWhileRunning();
    }

    /**
    * <summary>
    * Drops a question that can no longer be answered, and the rest of the line that asked it.
    * </summary>
    */
    private void DropQuestion()
    {
        if (_question is { } question)
        {
            _question = null;
            _stopsGlobal = true;
            question.SetResult(null);
        }
    }
}

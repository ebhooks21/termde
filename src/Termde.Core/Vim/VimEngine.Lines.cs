/**
* VimEngine.Lines.cs
* Author: Eric Hooks, 2026
* Purpose: The part of the Vim engine that finds the lines typed before a command, by their
* numbers, marks, and patterns, and goes to them when no command follows.
*/
using System.Text.RegularExpressions;
using Termde.Core.Text;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Vim;

/**
* <summary>
* The part of the <see cref="VimEngine"/> that finds the lines typed before a command.
* </summary>
*/
public sealed partial class VimEngine
{
    /** <summary>The lines last selected, which the command line starts with over a selection.</summary> */
    private const string SelectedLines = "'<,'>";

    /** <summary>What a command for lines says when there are none.</summary> */
    private const string NoFileOpen = "No file open";

    /**
    * <summary>
    * Goes to the last of the lines typed without a command, or the nearest there is. It is
    * no jump, except before a |, where Vim prints the lines: that is a jump, and they must
    * be in the text.
    * </summary>
    * <param name="line">What was typed; nothing happens without lines in it.</param>
    * <returns>What to say; null for nothing.</returns>
    */
    private ExMessage? GoTo(ExLine line)
    {
        if (line.Addresses.Count == 0)
        {
            return null;
        }

        (ExRange range, string? error) = Locate(line);
        bool isPrinted = line.ReadNext() is not null;
        error ??= isPrinted ? ExCommandTable.Check(range) : range.Last < 0 ? ExCommandTable.InvalidRange : null;
        if (error is not null)
        {
            return ExMessage.Error(error);
        }

        Act(editor =>
        {
            if (isPrinted)
            {
                AddJump(editor);
            }

            int start = editor.Text.GetLineStart(Math.Clamp(range.Last, 1, editor.Text.LineCount) - 1);
            Place(editor, new VimTarget(TextMotions.FirstNonBlank(editor.Text, start)));
        });
        return null;
    }

    /**
    * <summary>
    * Finds the lines typed before a command, which need not be in the text or in order. The
    * cursor goes to a line with a semicolon after it.
    * </summary>
    * <param name="line">What was typed.</param>
    * <returns>The lines, or the cursor's when none were typed; or why they cannot be found.</returns>
    */
    private (ExRange Range, string? Error) Locate(ExLine line)
    {
        // The command before this one may have shown another file
        Settle();
        if (_editor is not { } editor)
        {
            return (default, NoFileOpen);
        }

        ITextSnapshot text = editor.Text;
        long cursor = text.GetPosition(editor.Selections.Primary.Active).Line + 1;
        long first = cursor;
        long last = cursor;
        foreach (ExAddress address in line.Addresses)
        {
            first = last;
            last = cursor;
            foreach (ExAddressPart part in address.Parts)
            {
                if (part.Kind is ExAddressKind.Next or ExAddressKind.Previous or ExAddressKind.Substituted)
                {
                    // From line 0 a search finds the first line too, but only as the cursor's; otherwise 0 is no line
                    (int? found, string? error) = FindLine(part, text, last > 0 ? last : cursor);
                    if (found is not { } match)
                    {
                        return (default, error);
                    }

                    last = match;
                    continue;
                }

                if (part.Kind == ExAddressKind.Mark)
                {
                    VimPlace? place = _marks.Get(part.Mark, editor.Buffer);
                    if (place?.Buffer != editor.Buffer)
                    {
                        return (default, $"Mark {(place is null ? "not set" : "in another file")}: {part.Mark}");
                    }

                    last = Math.Min(place.Line + 1, text.LineCount);
                    continue;
                }

                last = part.Kind switch
                {
                    ExAddressKind.Number => part.Amount,
                    ExAddressKind.Last => text.LineCount,
                    ExAddressKind.Offset => last + part.Amount,
                    _ => cursor,
                };
            }

            if (address.MovesCursor)
            {
                // As in Vim it really goes there, and stays when what follows is wrong
                cursor = Math.Clamp(last, 0, text.LineCount);
                VimPlace place = new(editor.Buffer, (int)Math.Max(1, cursor) - 1, text.GetPosition(editor.Selections.Primary.Active).Column);
                Act(shown => Place(shown, new VimTarget(place.OffsetIn(text))));
            }
        }

        first = line.Addresses.Count < 2 ? last : first;
        return (new ExRange(Held(first), Held(last), text.LineCount, line.Addresses.Count > 0), null);
    }

    /**
    * <summary>
    * Holds a line's number in an int; any before the text is -1.
    * </summary>
    * <param name="line">The number.</param>
    * <returns>The number.</returns>
    */
    private static int Held(long line)
    {
        return (int)Math.Clamp(line, -1, int.MaxValue);
    }

    /**
    * <summary>
    * Finds the next or previous line in which a match starts, around the text's end when
    * needed. The search typed is then the last one.
    * </summary>
    * <param name="part">The part of the address that has the pattern.</param>
    * <param name="text">The text.</param>
    * <param name="from">The line to search from, whose own matches come last; 0 for before the first.</param>
    * <returns>The line, from 1; or why there is none.</returns>
    */
    private (int? Line, string? Error) FindLine(ExAddressPart part, ITextSnapshot text, long from)
    {
        bool backward = part.Kind == ExAddressKind.Previous;
        bool isSubstituted = part.Kind == ExAddressKind.Substituted;
        if ((part.Search is { } typed ? Complete(typed) : isSubstituted ? _substituteSearch : _search) is not { } search)
        {
            return (null, isSubstituted ? "No previous substitute pattern" : NoPattern);
        }

        int further = 0;
        if (part.Search is not null)
        {
            _searches.Add(part.Search.Pattern);
            _search = search;
            further = search.Offset is { IsLine: true } offset ? offset.Amount : 0;
        }

        VimPattern pattern = PatternOf(search);
        Mark(pattern);

        // Forward from the next line's start, backward from its own
        int line = (int)Math.Min(from, text.LineCount) - (backward ? 1 : 0);
        int start = line == text.LineCount ? text.Length + 1 : line < 0 ? 0 : text.GetLineStart(line);
        try
        {
            string searched = SearchedText(text);
            TextSpan? near = backward
                ? pattern.Previous(searched, start, match => match.Offset < start, quick: false)
                : VimSearch.First(pattern.Matches(searched, start, quick: false));
            TextSpan? found = near ?? (backward
                ? pattern.Previous(searched, TextMotions.LineStart(text, text.Length), _ => true, quick: false)
                : VimSearch.First(pattern.Matches(searched, 0, quick: false)));
            if (found is not { } match)
            {
                return (null, pattern.Error ?? $"Pattern not found: {search.Pattern}");
            }

            if (near is null)
            {
                Say(backward ? WrappedBack : WrappedForward, StyleTokens.Warning);
            }

            _workbench.RefreshEditorInput();
            return (Math.Clamp(text.GetPosition(match.Offset).Line + 1 + further, 1, text.LineCount), null);
        }
        catch (RegexMatchTimeoutException)
        {
            return (null, $"The search took too long: {search.Pattern}");
        }
    }
}

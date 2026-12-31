/**
* Editor.Diagnostics.cs
* Author: Eric Hooks, 2026
* Purpose: How an editor shows the problems found in its text: a sign in the gutter for the
* worst that starts on a line, a mark over the text each is in, and the one at the cursor; and
* moving the cursor to one.
*/

using Termde.Core.Diagnostics;
using Termde.Sdk.Diagnostics;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Editors;

/**
* <summary>
* The problems part of the <see cref="Editor"/>.
* </summary>
*/
public sealed partial class Editor
{
    /**
    * <summary>
    * The problem at the cursor: the worst whose text it is in or right after, or else the
    * worst that starts on its line, hints aside; null for none.
    * </summary>
    */
    public Diagnostic? CurrentDiagnostic
    {
        get
        {
            int cursor = Selections.Primary.Active;
            TextPosition position = Text.GetPosition(cursor);
            Diagnostic? around = null;
            Diagnostic? onLine = null;
            foreach (BufferDiagnostic problem in Buffer.Diagnostics)
            {
                Diagnostic diagnostic = problem.Diagnostic;
                if (diagnostic.Range.Start.Line > position.Line)
                {
                    break;
                }

                if (cursor >= problem.Span.Offset && cursor <= problem.Span.End && (around is null || diagnostic.Severity < around.Severity))
                {
                    around = diagnostic;
                }
                else if (diagnostic.Range.Start.Line == position.Line && diagnostic.Severity != DiagnosticSeverity.Hint && (onLine is null || diagnostic.Severity < onLine.Severity))
                {
                    onLine = diagnostic;
                }
            }

            return around ?? onLine;
        }
    }

    /**
    * <summary>
    * Puts a single cursor at a place in the text, or the nearest there is, and scrolls its
    * line to the middle of the editor when it is out of view.
    * </summary>
    * <param name="position">The place, its column in UTF-16 code units.</param>
    * <param name="isJump">Whether the user may want to come back to where the cursor is now; not in a file just opened for the place.</param>
    */
    public void GoTo(TextPosition position, bool isJump = true)
    {
        if (isJump)
        {
            Leaving?.Invoke(this, EventArgs.Empty);
        }

        ITextSnapshot text = Text;
        int line = Math.Clamp(position.Line, 0, text.LineCount - 1);
        MoveInView(text.GetLineStart(line) + Math.Clamp(position.Column, 0, text.GetLineLength(line)));
    }

    /**
    * <summary>
    * The sign column of a line's first row: the icon of the worst problem that starts on the
    * line. Hints have none.
    * </summary>
    * <param name="line">The line.</param>
    * <param name="start">The offset it starts at.</param>
    * <param name="length">Its length.</param>
    * <param name="icons">The icon style.</param>
    * <returns>The sign column's cells.</returns>
    */
    private StyledSpan Sign(int line, int start, int length, IconStyle icons)
    {
        DiagnosticSeverity worst = DiagnosticSeverity.Hint;
        for (int index = FirstDiagnostic(start); index < Buffer.Diagnostics.Count && Buffer.Diagnostics[index].Span.Offset <= start + length; index++)
        {
            Diagnostic diagnostic = Buffer.Diagnostics[index].Diagnostic;
            worst = diagnostic.Range.Start.Line == line && diagnostic.Severity < worst ? diagnostic.Severity : worst;
        }

        return worst == DiagnosticSeverity.Hint
            ? EmptySigns
            : new StyledSpan(DiagnosticStyles.IconOf(worst).Get(icons).PadRight(SignColumnWidth), DiagnosticStyles.TokenOf(worst));
    }

    /**
    * <summary>
    * Finds the first problem that starts at an offset or after it.
    * </summary>
    * <param name="offset">The offset.</param>
    * <returns>Its index in the buffer's problems; their count for none.</returns>
    */
    private int FirstDiagnostic(int offset)
    {
        IReadOnlyList<BufferDiagnostic> problems = Buffer.Diagnostics;
        int low = 0;
        int high = problems.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            (low, high) = problems[middle].Span.Offset < offset ? (middle + 1, high) : (low, middle);
        }

        return low;
    }

    /**
    * <summary>
    * The marks of the problems in a line, the worst first. One for a place between two
    * characters, or for the line break, marks the character there, or the line's last.
    * </summary>
    * <param name="start">The offset the line starts at.</param>
    * <param name="length">Its length.</param>
    * <returns>The marks.</returns>
    */
    private List<DiagnosticMark> DiagnosticMarks(int start, int length)
    {
        List<DiagnosticMark> marks = [];
        int end = start + length;
        foreach (BufferDiagnostic problem in Buffer.Diagnostics)
        {
            TextSpan span = problem.Span;
            if (span.Offset > end)
            {
                break;
            }

            if (span.End < start || length == 0 || (span.End == start && !span.IsEmpty))
            {
                continue;
            }

            int from = span.Offset >= end ? end - 1 : Math.Max(start, span.Offset);
            int to = Math.Max(from + 1, Math.Min(end, span.End));
            marks.Add(new DiagnosticMark(TextSpan.FromBounds(from, to), DiagnosticStyles.MarkOf(problem.Diagnostic), problem.Diagnostic.Severity));
        }

        marks.Sort((left, right) => left.Severity.CompareTo(right.Severity));
        return marks;
    }

    /**
    * <summary>
    * The mark over a cluster.
    * </summary>
    * <param name="marks">The line's marks, the worst first.</param>
    * <param name="offset">The offset the cluster starts at.</param>
    * <param name="length">Its length.</param>
    * <returns>The token of the worst problem it is in; empty for none.</returns>
    */
    private static string MarkAt(List<DiagnosticMark> marks, int offset, int length)
    {
        foreach (DiagnosticMark mark in marks)
        {
            if (mark.Span.Offset < offset + length && mark.Span.End > offset)
            {
                return mark.Token;
            }
        }

        return StyleTokens.Default;
    }

    /**
    * <summary>
    * Where a problem is marked.
    * </summary>
    * <param name="Span">The text.</param>
    * <param name="Token">The mark's token.</param>
    * <param name="Severity">How bad the problem is.</param>
    */
    private readonly record struct DiagnosticMark(TextSpan Span, string Token, DiagnosticSeverity Severity);
}

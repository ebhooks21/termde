/**
* Workbench.Completion.cs
* Author: Eric Hooks, 2026
* Purpose: Lays the list of completions out by the cursor, with what there is to read about
* the selected one beside it, and has the mouse work in it.
*/

using System.Text;
using Termde.Core.Completion;
using Termde.Core.Editors;
using Termde.Core.Text;
using Termde.Sdk.Input;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The mouse on the list of completions.
* </summary>
* <param name="Index">The completion to select.</param>
* <param name="IsAccepted">Whether it is put in the text, too.</param>
*/
public sealed record CompletionPress(int Index, bool IsAccepted);

/**
* <summary>
* The completing part of the <see cref="Workbench"/>.
* </summary>
*/
public sealed partial class Workbench
{
    /** <summary>The most completions in view at once.</summary> */
    public const int CompletionRows = 10;

    /** <summary>The most cells inside the list's box.</summary> */
    private const int CompletionWidth = 60;

    /** <summary>The most cells and rows inside the box beside it, and the fewest cells it is worth having with.</summary> */
    private const int DetailsWidth = 60, DetailsRows = 16, MinimumDetailsWidth = 24;

    /** <summary>The cells of a row beside its texts: a space, the icon and a space before them, and a space after them.</summary> */
    private const int CompletionPadding = 4;

    /** <summary>The cells between a completion's name and its description.</summary> */
    private const int CompletionGap = 2;

    /** <summary>The open list of completions; null for none.</summary> */
    private CompletionPopup? _completion;

    /** <summary>The cells its widest row takes.</summary> */
    private int _completionWidth;

    /** <summary>Which completion is in the list's first row.</summary> */
    private int _completionTop;

    /** <summary>Whether the list was closed because its editor no longer takes text, which is not told yet.</summary> */
    private bool _completionClosed;

    /** <summary>Raised when the list closed because its editor no longer takes text.</summary> */
    public event EventHandler? CompletionClosed;

    /** <summary>Raised when the mouse chose a completion.</summary> */
    public event EventHandler<CompletionPress>? CompletionPressed;

    /** <summary>The editor keys type text in now, which can be completed: not in Vim's Normal mode, for example.</summary> */
    public Editor? CompletableEditor => _editorInput?.View is { IsTyping: false } ? null : TypingEditor;

    /** <summary>Whether the list of completions is open.</summary> */
    public bool IsCompletionOpen => _completion is not null;

    /**
    * <summary>
    * Shows a list of completions, or closes it. It closes by itself when its editor no longer
    * takes text.
    * </summary>
    * <param name="popup">The list; null to close it.</param>
    */
    public void ShowCompletion(CompletionPopup? popup)
    {
        if (popup is null && _completion is null)
        {
            return;
        }

        if (popup is not null)
        {
            _completionWidth = CompletionPadding + popup.Entries.Max(entry =>
                StatusBarLayout.Measure(entry.Item.Label) + StatusBarLayout.Measure(entry.Item.Signature)
                + (entry.Item.Description.Length > 0 ? CompletionGap + StatusBarLayout.Measure(entry.Item.Description) : 0));
        }

        _completion = popup;
        Publish();
    }

    /** <summary>Says that the list was closed, once the snapshot without it is published.</summary> */
    private void TellCompletionClosed()
    {
        if (_completionClosed)
        {
            _completionClosed = false;
            CompletionClosed?.Invoke(this, EventArgs.Empty);
        }
    }

    /**
    * <summary>
    * Lays the list out: under the cursor's row, or over it where there is more room, its names
    * under what is typed of them.
    * </summary>
    * <returns>The list; null when none is open, or the cursor is not in view.</returns>
    */
    private CompletionView? BuildCompletion()
    {
        if (_completion is not { } popup)
        {
            return null;
        }

        if (popup.Editor != CompletableEditor)
        {
            _completion = null;
            _completionClosed = true;
            return null;
        }

        // After an edit the list is a moment older than the text
        int cursor = popup.Editor.Selections.Primary.Active;
        if (popup.Start > cursor || popup.Editor.GetCursorCell() is not { } cell)
        {
            return null;
        }

        CellRectangle content = _layout.Editor.Content;
        int bottom = _layout.StatusBar.IsShown ? _layout.StatusBar.Bounds.Y : _windowRows;
        int cursorRow = content.Y + cell.Row;
        int below = bottom - cursorRow - 1;
        int above = cursorRow - content.Y;
        int wanted = Math.Min(popup.Entries.Count, CompletionRows) + 2;
        bool isBelow = below >= wanted || below >= above;
        int height = Math.Min(wanted, isBelow ? below : above);
        int width = Math.Min(Math.Min(_completionWidth, CompletionWidth) + 2, _windowColumns);
        if (height < 3 || width < CompletionPadding + 3)
        {
            return null;
        }

        int typed = StatusBarLayout.Measure(popup.Editor.Text.GetText(popup.Start, cursor - popup.Start));
        int column = Math.Clamp(content.X + cell.Column - typed - CompletionPadding, 0, _windowColumns - width);
        CellRectangle box = new(column, isBelow ? cursorRow + 1 : cursorRow - height, width, height);
        int rows = height - 2;
        _completionTop = Math.Clamp(_completionTop, Math.Max(0, popup.Selected - rows + 1), popup.Selected);
        _completionTop = Math.Min(_completionTop, popup.Entries.Count - rows);
        IconStyle icons = CurrentIconStyle();
        CompletionRowView[] shown =
        [
            .. popup.Entries.Skip(_completionTop).Take(rows).Select((entry, index) => new CompletionRowView(CompletionLine(entry, icons, width - 2), _completionTop + index == popup.Selected)),
        ];
        return new CompletionView(box, shown, _completionTop, popup.Entries.Count, BuildDetails(popup, box, isBelow, content.Y, bottom));
    }

    /**
    * <summary>
    * Lays out what there is to read about the selected completion: at the right of the list,
    * or at its left where that has more room.
    * </summary>
    * <param name="popup">The list.</param>
    * <param name="list">Its box.</param>
    * <param name="isBelow">Whether it is under the cursor's row.</param>
    * <param name="top">The first row boxes may take.</param>
    * <param name="bottom">The row after the last they may.</param>
    * <returns>The box; null when there is nothing to read, or no room.</returns>
    */
    private CompletionDetailsView? BuildDetails(CompletionPopup popup, CellRectangle list, bool isBelow, int top, int bottom)
    {
        int right = _windowColumns - list.Right;
        bool isRight = right >= DetailsWidth + 2 || right >= list.X;
        int room = Math.Min(isRight ? right : list.X, DetailsWidth + 2) - 2;
        if (popup.Details.Count == 0 || room < MinimumDetailsWidth)
        {
            return null;
        }

        // A space on each side of the text
        int rows = Math.Min(DetailsRows, (isBelow ? bottom - list.Y : list.Bottom - top) - 2);
        StyledLine[] lines = [.. popup.Details.SelectMany(line => WrapLine(line, room - 2)).Take(rows + 1)];
        if (lines.Length > rows)
        {
            lines = [.. lines.Take(rows - 1), StyledLine.Plain(Ellipsis, StyleTokens.Muted)];
        }

        int width = lines.Max(line => line.Spans.Sum(span => StatusBarLayout.Measure(span.Text))) + 4;
        int height = lines.Length + 2;
        return new CompletionDetailsView(new CellRectangle(isRight ? list.Right : list.X - width, isBelow ? list.Y : list.Bottom - height, width, height), lines);
    }

    /**
    * <summary>
    * Writes a completion's row: its icon, its name with the characters that match marked, what
    * belongs to the name, and its description at the right.
    * </summary>
    * <param name="entry">The completion.</param>
    * <param name="icons">The icon style.</param>
    * <param name="width">The cells for it.</param>
    * <returns>The row, that wide.</returns>
    */
    private static StyledLine CompletionLine(CompletionEntry entry, IconStyle icons, int width)
    {
        (Icon icon, string token) = CompletionStyles.Of(entry.Item.Kind);
        List<StyledSpan> spans = [new(" "), new(icon.Get(icons), token), new(" ")];
        int room = width - CompletionPadding;
        string label = Cut(Printable(entry.Item.Label), room);
        string style = entry.Item.IsDeprecated ? StyleTokens.EditorDiagnosticDeprecated : StyleTokens.Default;
        HashSet<int> matched = [.. FuzzyMatcher.Match(entry.Query, label)?.Positions ?? []];
        StringBuilder run = new();
        for (int index = 0; index < label.Length; index++)
        {
            run.Append(label[index]);
            if (index + 1 == label.Length || matched.Contains(index) != matched.Contains(index + 1))
            {
                spans.Add(new StyledSpan(run.ToString(), matched.Contains(index) ? StyleTokens.CompletionMatch : style));
                run.Clear();
            }
        }

        room -= Measure(label);
        if (entry.Item.Signature.Length > 0 && room > 1)
        {
            string signature = Cut(Printable(entry.Item.Signature), room);
            spans.Add(new StyledSpan(signature, StyleTokens.Muted));
            room -= Measure(signature);
        }

        string description = entry.Item.Description.Length > 0 && room > CompletionGap + 1 ? Cut(Printable(entry.Item.Description), room - CompletionGap) : string.Empty;
        spans.Add(new StyledSpan(new string(' ', Math.Max(0, room - Measure(description)))));
        spans.Add(new StyledSpan(description, StyleTokens.Muted));
        spans.Add(new StyledSpan(" "));
        return new StyledLine([.. spans.Where(span => span.Text.Length > 0)]);
    }

    /**
    * <summary>
    * Handles a press of the mouse in the list: a click accepts a completion, and the wheel
    * goes through them. One in the box beside it does nothing.
    * </summary>
    * <param name="mouse">The mouse.</param>
    * <returns>True when it was in either.</returns>
    */
    private bool PressCompletion(MouseEvent mouse)
    {
        if (_completion is not { } popup || _current.Completion is not { } view)
        {
            return false;
        }

        bool isInList = view.Bounds.Contains(mouse.Column, mouse.Row);
        if (!isInList && view.Details?.Bounds.Contains(mouse.Column, mouse.Row) != true)
        {
            return false;
        }

        int row = mouse.Row - view.Bounds.Y - 1;
        if (isInList && mouse.Button is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            int index = Math.Clamp(popup.Selected + (mouse.Button == MouseButton.WheelUp ? -WheelLines : WheelLines), 0, popup.Entries.Count - 1);
            CompletionPressed?.Invoke(this, new CompletionPress(index, IsAccepted: false));
        }
        else if (isInList && mouse.Button == MouseButton.Left && row >= 0 && row < view.Rows.Count)
        {
            CompletionPressed?.Invoke(this, new CompletionPress(view.First + row, IsAccepted: true));
        }

        return true;
    }
}

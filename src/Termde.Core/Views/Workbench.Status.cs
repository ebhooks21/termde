/**
* Workbench.Status.cs
* Author: Eric Hooks, 2026
* Purpose: The status bar part of the workbench: the segments features set, the key sequence
* in progress, short messages, and the segments for the view the editor area shows (an
* editor's mode, Selecting in selection mode; its file, marked when it has unsaved changes or
* is read-only; the problem at its cursor; its cursor's line out of the lines and as a percentage; its cursor's line and
* column; the indentation in effect; its file type; and its encoding and line ending; or the
* lines a text view shows), laid out in the status bar's row.
*/

using System.Globalization;
using Termde.Core.Buffers;
using Termde.Core.Diagnostics;
using Termde.Core.Editors;
using Termde.Sdk.Keymaps;
using Termde.Sdk.Keys;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The status bar part of the <see cref="Workbench"/>.
* </summary>
*/
public sealed partial class Workbench
{
    /** <summary>The status segment that shows the key sequence in progress.</summary> */
    public const string PendingKeysSegmentId = "keys.pending";

    /** <summary>The status segment that shows <see cref="ShowStatusMessage"/>'s message.</summary> */
    public const string MessageSegmentId = "workbench.message";

    /** <summary>The status segment that shows the editor's mode: Selecting, in selection mode, or the mode of the way of editing in use, such as Vim's.</summary> */
    public const string ModeSegmentId = "workbench.mode";

    /** <summary>The status segment that shows what is typed of a command of the way of editing in use, such as Vim's 2d.</summary> */
    public const string PendingInputSegmentId = "workbench.pendingInput";

    /** <summary>The status segment that shows what else the way of editing says, such as that Vim mode records a macro.</summary> */
    public const string InputNoteSegmentId = "workbench.inputNote";

    /** <summary>The status segment that shows the path of the file the editor area shows, with its markers.</summary> */
    public const string FileSegmentId = "workbench.file";

    /** <summary>What the mode segment says in selection mode.</summary> */
    public const string SelectingText = "Selecting";

    /** <summary>The status segment that shows the cursor's line out of the lines, and as a percentage, or the lines a text view shows.</summary> */
    public const string LinesSegmentId = "workbench.lines";

    /** <summary>The status segment that shows the cursor's line and column.</summary> */
    public const string CursorSegmentId = "workbench.cursor";

    /** <summary>The status segment that shows the indentation in effect: Spaces and a level's size, or Tabs and their width.</summary> */
    public const string IndentationSegmentId = "workbench.indentation";

    /** <summary>The status segment that shows the file's type.</summary> */
    public const string FileTypeSegmentId = "workbench.file-type";

    /** <summary>The status segment that shows the file's encoding and line ending.</summary> */
    public const string EncodingSegmentId = "workbench.encoding";

    /** <summary>The status segment that shows the problem at the cursor.</summary> */
    public const string DiagnosticSegmentId = "workbench.diagnostic";

    /** <summary>How long the message about a key sequence that is not bound stays.</summary> */
    public static readonly TimeSpan NotBoundMessageDuration = TimeSpan.FromSeconds(5);

    /** <summary>Between neighboring status segments.</summary> */
    public static readonly Icon StatusSeparatorIcon = new("\u2502", "\u2502", "|");

    /** <summary>Replaces what is cut from a shortened status segment.</summary> */
    public static readonly Icon ShortenedIcon = new("\u2026", "\u2026", "...");

    /** <summary>Marks a read-only file in the status bar.</summary> */
    public static readonly Icon ReadOnlyIcon = new("\uF023", "[RO]", "[RO]");

    /** <summary>The priority of messages, the keys in progress, and the icon bar's selection: kept, whole while anything else can make room, over the rest.</summary> */
    private const int MessagePriority = 300;

    /** <summary>The order and priority of the editor's mode: before the file's path, and kept over it.</summary> */
    private const int ModeOrder = -200, ModePriority = 150;

    /** <summary>The order and priority of the file's path: first at the left; shortened from its start before other segments are left out.</summary> */
    private const int FileOrder = -100, FilePriority = 100;

    /** <summary>The order and priority of the problem at the cursor: after the file's path, which it is shortened before; the segments of lower priority make room for the whole of it.</summary> */
    private const int DiagnosticOrder = -50, DiagnosticPriority = 60;

    /** <summary>The order and priority of the cursor's line out of the lines: first of the workbench's at the right.</summary> */
    private const int LinesOrder = 100, LinesPriority = 50;

    /** <summary>The order and priority of the cursor's line and column: kept the longest of the workbench's at the right.</summary> */
    private const int CursorOrder = 200, CursorPriority = 200;

    /** <summary>The order and priority of the indentation: after the cursor's line and column, and left out before the file type.</summary> */
    private const int IndentationOrder = 240, IndentationPriority = 30;

    /** <summary>The order and priority of the file type: before the encoding, and kept over it and the indentation.</summary> */
    private const int FileTypeOrder = 260, FileTypePriority = 40;

    /** <summary>The order and priority of the encoding and line ending: at the right edge, and left out first.</summary> */
    private const int EncodingOrder = 300, EncodingPriority = 25;

    /** <summary>The status bar segments set, in the order they were added.</summary> */
    private readonly List<StatusSegment> _status = [];

    /** <inheritdoc/> */
    public void SetStatus(StatusSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        int index = _status.FindIndex(existing => existing.Id == segment.Id);
        if (index >= 0)
        {
            if (_status[index] == segment)
            {
                return;
            }

            _status[index] = segment;
        }
        else
        {
            _status.Add(segment);
        }

        Publish();
    }

    /** <inheritdoc/> */
    public void RemoveStatus(string id)
    {
        if (_status.RemoveAll(segment => segment.Id == id) > 0)
        {
            if (id == MessageSegmentId)
            {
                _messageExpires = null;
                ScheduleExpiry();
            }

            Publish();
        }
    }

    /** <inheritdoc/> */
    public void ShowStatusMessage(string text, TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(text);
        _messageExpires = _time.GetUtcNow() + duration;
        SetStatus(new StatusSegment(MessageSegmentId, text, StyleTokens.StatusBarMessage, StatusAlignment.Left)
        {
            Priority = MessagePriority,
            Truncation = StatusTruncation.End,
            KeepWhole = true,
        });
        ScheduleExpiry();
    }

    /**
    * <summary>
    * Shows the key sequence in progress at the right of the status bar. A new sequence
    * replaces the message about the last one.
    * </summary>
    * <param name="pending">The keys pressed so far; empty when no sequence is in progress.</param>
    */
    private void ShowPendingKeys(KeySequence pending)
    {
        if (pending.Count == 0)
        {
            RemoveStatus(PendingKeysSegmentId);
            return;
        }

        RemoveStatus(MessageSegmentId);
        SetStatus(new StatusSegment(PendingKeysSegmentId, pending.ToString(), StyleTokens.StatusBarPendingKeys, StatusAlignment.Right) { Priority = MessagePriority });
    }

    /**
    * <summary>
    * Says that a key sequence was dropped. A single key that is not bound is left to the
    * editor, which types it, so it gets no message.
    * </summary>
    * <param name="notBound">The keys.</param>
    */
    private void ReportNotBound(KeysNotBound notBound)
    {
        if (notBound.Keys.Count > 1)
        {
            ShowStatusMessage($"{notBound.Keys} is not bound to a command", NotBoundMessageDuration);
        }
    }

    /**
    * <summary>
    * Lays out the status bar: the selected icon bar entry's title while the icon bar has the
    * focus, the segments set, and those for the view the editor area shows. While the line
    * typed in the command line is completed, what it can become takes the row, as in Vim.
    * </summary>
    * <param name="iconBar">What the icon bar shows.</param>
    * <param name="editorView">The view the editor area shows; null for none.</param>
    * <returns>The status bar.</returns>
    */
    private StatusBarView BuildStatus(IconBarView iconBar, ContentView? editorView)
    {
        CellRectangle bar = _layout.StatusBar.Bounds;
        if (_editorInput?.View.Line is { Choices.Count: > 0 } line)
        {
            return ChoiceBarLayout.LayOut(line.Choices, line.Selected, bar.X, bar.Width);
        }

        StatusSegment[] selection = BuildIconBarSelection(iconBar) is { } segment ? [segment] : [];
        IconStyle style = CurrentIconStyle();
        return StatusBarLayout.LayOut(
            [.. selection, .. _status, .. BuildViewStatus(editorView, style)],
            bar.X,
            bar.Width,
            StatusSeparatorIcon.Get(style),
            ShortenedIcon.Get(style));
    }

    /**
    * <summary>
    * Makes the segments for the view the editor area shows: for an editor, its file's path
    * and markers, the problem at the cursor, the cursor's line out of the lines and as a percentage, its line and
    * column (in cells, as editors count them), the indentation in effect, the file type, and
    * the encoding and line ending; for a text view, the lines it shows.
    * </summary>
    * <param name="view">The view; null for none.</param>
    * <param name="style">The icon style, for the markers.</param>
    * <returns>The segments.</returns>
    */
    private IEnumerable<StatusSegment> BuildViewStatus(ContentView? view, IconStyle style)
    {
        if (view is TextView text)
        {
            string shown = text.LineCount == 0
                ? "empty"
                : string.Create(CultureInfo.InvariantCulture, $"{text.TopLine + 1}-{text.TopLine + text.Lines.Count} of {text.LineCount}");
            yield return new StatusSegment(LinesSegmentId, shown, StyleTokens.StatusBarPosition, StatusAlignment.Right) { Order = LinesOrder, Priority = LinesPriority };
            yield break;
        }

        if (view is not EditorView editor || ActiveEditor is not { } active)
        {
            yield break;
        }

        if (_editorInput?.View is { } input)
        {
            yield return new StatusSegment(ModeSegmentId, input.Text, input.Style, StatusAlignment.Left) { Order = ModeOrder, Priority = ModePriority };
            if (input.Note.Length > 0)
            {
                yield return new StatusSegment(InputNoteSegmentId, input.Note, StyleTokens.StatusBarPendingKeys, StatusAlignment.Left) { Order = ModeOrder + 1, Priority = ModePriority };
            }

            if (input.Pending.Length > 0)
            {
                yield return new StatusSegment(PendingInputSegmentId, input.Pending, StyleTokens.StatusBarPendingKeys, StatusAlignment.Right) { Priority = MessagePriority };
            }
        }
        else if (active.IsSelecting)
        {
            yield return new StatusSegment(ModeSegmentId, SelectingText, StyleTokens.StatusBarMode, StatusAlignment.Left) { Order = ModeOrder, Priority = ModePriority };
        }

        EditorBuffer buffer = active.Buffer;
        string file = buffer.Path is null ? buffer.Name : _files.DisplayInWorkspace(buffer.Path);
        if (buffer.File.IsReadOnly)
        {
            file += " " + ReadOnlyIcon.Get(style);
        }

        if (buffer.IsModified)
        {
            file += " " + ModifiedTabIcon.Get(style);
        }

        yield return new StatusSegment(FileSegmentId, file, StyleTokens.StatusBarFile, StatusAlignment.Left)
        {
            Order = FileOrder,
            Priority = FilePriority,
            Truncation = StatusTruncation.Start,
        };

        if (active.CurrentDiagnostic is { } diagnostic)
        {
            yield return new StatusSegment(DiagnosticSegmentId, $"{DiagnosticStyles.IconOf(diagnostic.Severity).Get(style)} {DiagnosticText.Line(diagnostic)}", StyleTokens.StatusBar, StatusAlignment.Left)
            {
                Order = DiagnosticOrder,
                Priority = DiagnosticPriority,
                Truncation = StatusTruncation.End,
                KeepWhole = true,
            };
        }

        int line = editor.Cursor.Line + 1;
        int lines = Math.Max(1, editor.LineCount);
        long percent = line * 100L / lines;
        yield return new StatusSegment(LinesSegmentId, string.Create(CultureInfo.InvariantCulture, $"Ln {line}/{lines} {percent}%"), StyleTokens.StatusBarPosition, StatusAlignment.Right)
        {
            Order = LinesOrder,
            Priority = LinesPriority,
        };
        yield return new StatusSegment(CursorSegmentId, string.Create(CultureInfo.InvariantCulture, $"{line}:{editor.CursorCell + 1}"), StyleTokens.StatusBarPosition, StatusAlignment.Right)
        {
            Order = CursorOrder,
            Priority = CursorPriority,
        };
        EditorOptions options = active.Options;
        string indentation = options.InsertSpaces
            ? string.Create(CultureInfo.InvariantCulture, $"Spaces: {options.IndentSize}")
            : string.Create(CultureInfo.InvariantCulture, $"Tabs: {options.TabSize}");
        yield return new StatusSegment(IndentationSegmentId, indentation, StyleTokens.StatusBarIndentation, StatusAlignment.Right)
        {
            Order = IndentationOrder,
            Priority = IndentationPriority,
        };
        yield return new StatusSegment(FileTypeSegmentId, buffer.FileType.Name, StyleTokens.StatusBarFileType, StatusAlignment.Right)
        {
            Order = FileTypeOrder,
            Priority = FileTypePriority,
        };
        yield return new StatusSegment(EncodingSegmentId, $"{buffer.File.Encoding.DisplayName} {buffer.Text.LineEnding.ToDisplayName()}", StyleTokens.StatusBarEncoding, StatusAlignment.Right)
        {
            Order = EncodingOrder,
            Priority = EncodingPriority,
        };
    }
}

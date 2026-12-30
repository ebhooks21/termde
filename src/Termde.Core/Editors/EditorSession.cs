/**
* EditorSession.cs
* Author: Eric Hooks, 2026
* Purpose: The editors' part of the session: the files open in tabs, in the tabs' order, each
* with its selections, its scroll position, and the file type chosen for it, and the order
* they were last shown in, the one on top first. A file deleted since is left out; an
* untitled buffer is not kept.
*/

using Microsoft.Extensions.Logging;
using Termde.Core.Buffers;
using Termde.Core.Files;
using Termde.Core.FileTypes;
using Termde.Core.Sessions;
using Termde.Core.Text;
using Termde.Core.Views;
using Termde.Sdk.FileTypes;
using Termde.Sdk.Text;
using Termde.Sdk.Views;

namespace Termde.Core.Editors;

/**
* <summary>
* Keeps the editors in the session. Restoring opens each file in a tab of its own, as one
* opened again; a file that looks binary opens without asking, as it was asked about when it
* first opened.
* </summary>
* <param name="workbench">The workbench whose editors these are.</param>
* <param name="buffers">Opens the files.</param>
* <param name="logger">Records files that cannot be opened again.</param>
*/
public sealed partial class EditorSession(Workbench workbench, BufferManager buffers, ILogger<EditorSession> logger) : ISessionPart
{
    /** <summary>The part's table in the session file.</summary> */
    public const string PartName = "editors";

    /** <summary>The most tabs kept and restored; those past it are left out.</summary> */
    public const int MaxTabs = 256;

    /** <summary>The key of the list of tabs.</summary> */
    private const string TabsKey = "tabs";

    /** <summary>The key of the tabs' indices, the most recently shown first.</summary> */
    private const string RecentKey = "recent";

    /** <summary>The key of a tab's file.</summary> */
    private const string PathKey = "path";

    /** <summary>The key of a tab's selections, each as its anchor's line and column, then its cursor's.</summary> */
    private const string SelectionsKey = "selections";

    /** <summary>The key of the index of the primary selection.</summary> */
    private const string PrimaryKey = "primary";

    /** <summary>The key of the line at the top.</summary> */
    private const string TopLineKey = "top-line";

    /** <summary>The key of which row of the top line is at the top, with soft wrap.</summary> */
    private const string TopRowKey = "top-row";

    /** <summary>The key of the cell at the text's left edge.</summary> */
    private const string LeftCellKey = "left-cell";

    /** <summary>The key of the file type chosen for the tab's file; absent when its type is detected.</summary> */
    private const string FileTypeKey = "file-type";

    /** <inheritdoc/> */
    public string Name => PartName;

    /** <inheritdoc/> */
    public void Save(SessionTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        Dictionary<string, Editor> editors = workbench.Editors.ToDictionary(editor => editor.Id, StringComparer.Ordinal);
        List<Editor> tabs = [.. workbench.TabIds
            .Select(id => editors.GetValueOrDefault(id))
            .OfType<Editor>()
            .Where(editor => editor.Buffer.Path is not null)
            .Take(MaxTabs)];
        if (tabs.Count == 0)
        {
            return;
        }

        foreach (Editor editor in tabs)
        {
            SessionTable tab = table.AddTable(TabsKey);
            tab.SetPath(PathKey, editor.Buffer.Path!);
            ITextSnapshot text = editor.Text;
            SelectionSet covered = editor.CoveredSelections;
            tab.Set(SelectionsKey, covered.Selections.Select(selection => Numbers(text, selection)));
            tab.Set(PrimaryKey, covered.PrimaryIndex);
            tab.Set(TopLineKey, editor.TopLine);
            tab.Set(TopRowKey, editor.TopRow);
            tab.Set(LeftCellKey, editor.LeftCell);
            if (editor.Buffer.FileTypeSource == FileTypeSource.Chosen)
            {
                tab.Set(FileTypeKey, editor.Buffer.FileType.Id);
            }
        }

        // The workbench lists its editors as last shown, the one on top last
        table.Set(RecentKey, workbench.Editors.Reverse().Select(editor => tabs.IndexOf(editor)).Where(index => index >= 0));
    }

    /**
    * <summary>
    * Opens each tab's file in a tab of its own, in order, with the file type chosen for it
    * while termde still has that type, and its selections and scroll position as far as the
    * file still has them, then shows them again from the least
    * recently shown, so the one on top is on top again and switching tabs by recency goes
    * as it did.
    * </summary>
    * <param name="table">The part's table.</param>
    */
    public void Restore(SessionTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        List<Editor?> restored = [];
        foreach (SessionTable tab in table.GetTables(TabsKey).Take(MaxTabs))
        {
            // A tab that cannot open keeps its index, so the recent indices still match
            Editor? editor = tab.GetPath(PathKey) is { } path ? Open(path) : null;
            restored.Add(editor);
            if (editor is not null)
            {
                if (tab.GetString(FileTypeKey) is { } id && buffers.FileTypes.TryGet(id, out FileTypeDefinition? fileType))
                {
                    buffers.SetFileType(editor.Buffer, fileType);
                }

                Place(editor, tab);
            }
        }

        int[] recent = [.. table.GetInts(RecentKey).Where(index => index >= 0 && index < restored.Count).Distinct()];
        foreach (int index in recent.Reverse())
        {
            if (restored[index] is { } editor)
            {
                workbench.ShowBuffer(editor.Buffer);
            }
        }
    }

    /**
    * <summary>
    * Opens a file again in a tab of its own, unless it is gone or not a file now.
    * </summary>
    * <param name="path">The file's full path.</param>
    * <returns>Its editor; null when it did not open.</returns>
    */
    private Editor? Open(string path)
    {
        if (!File.Exists(path) || SpecialFiles.IsSpecial(path))
        {
            return null;
        }

        try
        {
            return workbench.ShowBuffer(buffers.Open(path, allowBinary: true), EditorPlacement.OwnTab);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TextTooLongException)
        {
            LogCannotOpen(path, exception.Message);
            return null;
        }
    }

    /**
    * <summary>
    * Puts an editor's selections and scroll position back, kept in its text.
    * </summary>
    * <param name="editor">The editor.</param>
    * <param name="tab">Its tab's table.</param>
    */
    private static void Place(Editor editor, SessionTable tab)
    {
        ITextSnapshot text = editor.Text;
        List<Selection> selections = [];
        foreach (IReadOnlyList<int> numbers in tab.GetIntLists(SelectionsKey))
        {
            if (numbers is [int anchorLine, int anchorColumn, int activeLine, int activeColumn])
            {
                selections.Add(new Selection(Offset(text, anchorLine, anchorColumn), Offset(text, activeLine, activeColumn)));
            }
        }

        if (selections.Count > 0)
        {
            editor.SetSelections(new SelectionSet(selections, Math.Clamp(tab.GetInt(PrimaryKey, 0), 0, selections.Count - 1)));
        }

        editor.ScrollTo(tab.GetInt(TopLineKey, 0), tab.GetInt(TopRowKey, 0), tab.GetInt(LeftCellKey, 0));
    }

    /**
    * <summary>
    * A selection as it is written: its anchor's line and column, then its cursor's.
    * </summary>
    * <param name="text">The text it is in.</param>
    * <param name="selection">The selection.</param>
    * <returns>The four numbers.</returns>
    */
    private static IEnumerable<int> Numbers(ITextSnapshot text, Selection selection)
    {
        TextPosition anchor = text.GetPosition(selection.Anchor);
        TextPosition active = text.GetPosition(selection.Active);
        return [anchor.Line, anchor.Column, active.Line, active.Column];
    }

    /**
    * <summary>
    * The offset of a line and column, kept in the text: past the last line is the last
    * line, and past a line's end its end.
    * </summary>
    * <param name="text">The text.</param>
    * <param name="line">The line, from zero.</param>
    * <param name="column">The column, from zero.</param>
    * <returns>The offset.</returns>
    */
    private static int Offset(ITextSnapshot text, int line, int column)
    {
        int kept = Math.Clamp(line, 0, text.LineCount - 1);
        return text.GetOffset(new TextPosition(kept, Math.Clamp(column, 0, text.GetLineLength(kept))));
    }

    /**
    * <summary>Logs a file that could not be opened again.</summary>
    * <param name="path">The file.</param>
    * <param name="problem">Why.</param>
    */
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot open {Path} again from the session: {Problem}")]
    private partial void LogCannotOpen(string path, string problem);
}

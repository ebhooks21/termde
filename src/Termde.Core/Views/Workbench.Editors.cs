/**
* Workbench.Editors.cs
* Author: Eric Hooks, 2026
* Purpose: The workbench's editors: showing a buffer in the editor area (in the editor it
* already has, or a new one), closing a buffer's editor, which editor the editor area shows,
* publishing a snapshot when that editor changes, and where the text cursor shows.
*/

using Termde.Core.Buffers;
using Termde.Core.Editors;
using Termde.Sdk.Views;

namespace Termde.Core.Views;

/**
* <summary>
* The editors part of the <see cref="Workbench"/>.
* </summary>
*/
public sealed partial class Workbench
{
    /** <summary>The editor a mouse drag is selecting in; null when none is.</summary> */
    private Editor? _selecting;

    /** <summary>Whether editor changes wait for the caller to publish, as while laying out.</summary> */
    private bool _quiet;

    /** <summary>The editor the editor area showed at the last publish.</summary> */
    private Editor? _lastActiveEditor;

    /**
    * <summary>
    * Raised after a snapshot in which the editor area shows a different editor than before,
    * or none: the new one, or null.
    * </summary>
    */
    public event EventHandler<Editor?>? ActiveEditorChanged;

    /** <summary>The editor the editor area shows: its view on top, when that is an editor; null otherwise.</summary> */
    public Editor? ActiveEditor => _views[WorkbenchRegion.Editor] is [.., EditorOpenView top] ? top.Editor : null;

    /** <summary>The editors open in the editor area, in the order they were last shown, the one on top last.</summary> */
    public IReadOnlyList<Editor> Editors => [.. _views[WorkbenchRegion.Editor].OfType<EditorOpenView>().Select(view => view.Editor)];

    /**
    * <summary>
    * Shows a buffer in the editor area: puts its editor on top, making one the first time,
    * in a new tab after the others, and gives the editor area the focus.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>The buffer's editor.</returns>
    */
    public Editor ShowBuffer(EditorBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        List<OpenView> views = _views[WorkbenchRegion.Editor];
        int index = views.FindIndex(view => view is EditorOpenView open && open.Editor.Buffer == buffer);
        EditorOpenView shown;
        if (index >= 0)
        {
            shown = (EditorOpenView)views[index];
            views.RemoveAt(index);
        }
        else
        {
            Editor editor = new(buffer, _settings);
            CellRectangle content = _layout.Editor.Content;
            editor.SetSize(content.Width, content.Height);
            editor.Changed += OnEditorChanged;
            shown = new EditorOpenView(editor);
            _tabs.Add(shown);
        }

        views.Add(shown);
        _focus = WorkbenchRegion.Editor;
        Publish();
        return shown.Editor;
    }

    /**
    * <summary>
    * Closes a buffer's editor, if it has one.
    * </summary>
    * <param name="buffer">The buffer.</param>
    * <returns>True when it had one.</returns>
    */
    public bool CloseEditor(EditorBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        List<OpenView> views = _views[WorkbenchRegion.Editor];
        int index = views.FindIndex(view => view is EditorOpenView open && open.Editor.Buffer == buffer);
        if (index < 0)
        {
            return false;
        }

        Remove(views, index);
        Publish();
        return true;
    }

    /**
    * <summary>
    * Stops listening to an editor and disposes it.
    * </summary>
    * <param name="editor">The editor.</param>
    */
    private void Detach(Editor editor)
    {
        editor.Changed -= OnEditorChanged;
        editor.Dispose();
        if (_selecting == editor)
        {
            _selecting = null;
        }
    }

    /**
    * <summary>
    * Publishes a snapshot when the editor the editor area shows changes, unless the caller
    * publishes.
    * </summary>
    * <param name="sender">The editor.</param>
    * <param name="e">Nothing.</param>
    */
    private void OnEditorChanged(object? sender, EventArgs e)
    {
        if (!_quiet && sender == ActiveEditor)
        {
            Publish();
        }
    }

    /**
    * <summary>
    * Raises <see cref="ActiveEditorChanged"/> when the editor the editor area shows is not
    * the one it showed at the last publish.
    * </summary>
    */
    private void RaiseActiveEditorChanged()
    {
        Editor? active = ActiveEditor;
        if (active != _lastActiveEditor)
        {
            _lastActiveEditor = active;
            ActiveEditorChanged?.Invoke(this, active);
        }
    }

    /**
    * <summary>
    * Where the text cursor shows: on the primary cursor of the editor the editor area
    * shows, while the editor area has the focus, no menu is open, and the cursor is in view.
    * </summary>
    * <returns>The cursor, in the window's cells; null to hide it.</returns>
    */
    private CursorView? BuildCursor()
    {
        if (IsMenuOpen || _focus != WorkbenchRegion.Editor || ActiveEditor is not { } editor || editor.GetCursorCell() is not { } cell)
        {
            return null;
        }

        CellRectangle content = _layout.Editor.Content;
        EditorOptions options = editor.Options;
        return new CursorView(content.X + cell.Column, content.Y + cell.Row, options.CursorShape, options.CursorBlinking);
    }
}
